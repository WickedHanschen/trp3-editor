"""Independent check of a profile export (shares no code with the app).

Usage: py -I verify_export.py <totalRP3.lua> <export.txt>

Decodes every "-----BEGIN TRP3 PROFILE-----" / "TRP3 COMPANION PROFILE" block the way
Total RP 3 does (base64 -> raw deflate -> CBOR [version, profileID, profile]) and checks
that it holds exactly the profile with that ID in the Lua file:
profileName + player for characters, profileName + data + PE for companions.
"""
import base64
import os
import re
import struct
import sys
import zlib

sys.dont_write_bytecode = True   # no __pycache__ (it would hold this computer's paths)
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import verify  # noqa: E402  (the independent Lua parser)


class CborError(Exception):
    pass


def cbor(data):
    pos = 0

    def arg(info):
        nonlocal pos
        if info < 24:
            return info
        n = {24: 1, 25: 2, 26: 4, 27: 8}.get(info)
        if n is None:
            raise CborError("unsupported length")
        v = int.from_bytes(data[pos:pos + n], "big")
        pos += n
        return v

    def item():
        nonlocal pos
        b = data[pos]
        pos += 1
        major, info = b >> 5, b & 31
        if major == 0:
            return arg(info)
        if major == 1:
            return -1 - arg(info)
        if major in (2, 3):
            n = arg(info)
            s = data[pos:pos + n]
            pos += n
            return s.decode("utf-8")
        if major == 4:
            return [item() for _ in range(arg(info))]
        if major == 5:
            out = {}
            for _ in range(arg(info)):
                k = item()
                if k in out:
                    raise CborError("duplicate key")
                out[k] = item()
            return out
        if major == 7:
            if info == 20:
                return False
            if info == 21:
                return True
            if info == 27:
                v = struct.unpack(">d", data[pos:pos + 8])[0]
                pos += 8
                return v
        raise CborError(f"unsupported item {b:#x}")

    v = item()
    if pos != len(data):
        raise CborError("trailing bytes")
    return v


def main():
    sys.stdout.reconfigure(encoding="utf-8", errors="backslashreplace")
    lua = verify.load(sys.argv[1])
    text = open(sys.argv[2], encoding="utf-8").read()
    chars = lua.get("TRP3_Profiles", {})
    comps = lua.get("TRP3_Companions", {}).get("player", {})
    fails = 0
    blocks = re.findall(r"-----BEGIN ([^-\n]+)-----\n(.*?)\n-----END \1-----", text, re.S)
    for label, body in blocks:
        head, _, b64 = body.partition("\n\n")
        headers = dict(line.split(": ", 1) for line in head.split("\n") if ": " in line)
        if any(len(line) > 78 for line in b64.split("\n")):
            print("  FAIL base64 lines longer than 78")
            fails += 1
        raw = base64.b64decode("".join(b64.split()), validate=True)
        version, pid, prof = cbor(zlib.decompress(raw, -15))   # raw deflate, as C_EncodingUtil.CompressString
        if label == "TRP3 PROFILE":
            src = chars.get(pid)
            want = None if src is None else {"profileName": src.get("profileName"), "player": src.get("player")}
        elif label == "TRP3 COMPANION PROFILE":
            src = comps.get(pid)
            want = None if src is None else {"profileName": src.get("profileName"), "data": src.get("data"), "PE": src.get("PE")}
        else:
            print(f"  FAIL unknown label {label}")
            fails += 1
            continue
        ok = want is not None and prof == want and headers.get("Name") == prof.get("profileName") and isinstance(version, int)
        if not ok:
            fails += 1
            print(f"  FAIL {label} {pid}: content differs from the file")
    print(f"  {len(blocks)} blocks checked against the Lua file, {fails} failures")
    print("  VERIFY EXPORT OK" if fails == 0 and blocks else "  VERIFY EXPORT FAILED")
    sys.exit(0 if fails == 0 and blocks else 1)


if __name__ == "__main__":
    main()

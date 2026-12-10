"""Independent check of a saved totalRP3.lua (shares no code with the app).

Usage: py -I verify.py <original.lua> <saved.lua> [expected.json]

Parses both files as Lua SavedVariables (byte-level strings, \\ddd escapes, comments),
then compares the data. Without expected.json it only checks that both files parse.
With it, every difference must be one the test asked for:
  - each expected path has exactly the expected value;
  - in changed profiles, a block's "v" may only go up by one;
  - profiles listed as new must exist (and match their source apart from the name),
    profiles listed as deleted must be gone;
  - nothing else may differ.
"""
import json
import sys

ABSENT = object()


class LuaError(Exception):
    pass


class Parser:
    def __init__(self, data: bytes):
        self.d = data
        self.i = 0
        self.n = len(data)

    def err(self, msg):
        line = self.d.count(b"\n", 0, self.i) + 1
        raise LuaError(f"{msg} at line {line}")

    def ws(self):
        d, n = self.d, self.n
        while self.i < n:
            c = d[self.i]
            if c in b" \t\r\n":
                self.i += 1
            elif d.startswith(b"--", self.i):
                if d.startswith(b"--[[", self.i):
                    j = d.find(b"]]", self.i)
                    if j < 0:
                        self.err("unclosed long comment")
                    self.i = j + 2
                else:
                    j = d.find(b"\n", self.i)
                    self.i = n if j < 0 else j + 1
            else:
                break

    def name(self):
        j = self.i
        while self.i < self.n and (chr(self.d[self.i]).isalnum() or self.d[self.i] == ord("_")):
            self.i += 1
        if j == self.i:
            self.err("name expected")
        return self.d[j:self.i].decode("ascii")

    def string(self):
        q = self.d[self.i]
        self.i += 1
        out = bytearray()
        d = self.d
        while True:
            if self.i >= self.n:
                self.err("unclosed string")
            c = d[self.i]
            if c == q:
                self.i += 1
                break
            if c == 10:
                self.err("newline inside string")
            if c == 92:  # backslash
                self.i += 1
                e = d[self.i]
                simple = {ord("n"): 10, ord("t"): 9, ord("r"): 13, ord("a"): 7, ord("b"): 8,
                          ord("f"): 12, ord("v"): 11, 92: 92, 34: 34, 39: 39, 10: 10}
                if e in simple:
                    out.append(simple[e])
                    self.i += 1
                elif 48 <= e <= 57:
                    j = self.i
                    while self.i < self.n and self.i - j < 3 and 48 <= d[self.i] <= 57:
                        self.i += 1
                    v = int(d[j:self.i])
                    if v > 255:
                        self.err("escape too large")
                    out.append(v)
                else:
                    self.err("invalid escape \\" + chr(e))
                continue
            out.append(c)
            self.i += 1
        try:
            return out.decode("utf-8")
        except UnicodeDecodeError as x:
            self.err("string is not valid UTF-8: " + str(x))

    def number(self):
        j = self.i
        if self.d[self.i] == ord("-"):
            self.i += 1
        while self.i < self.n and (chr(self.d[self.i]).isdigit() or self.d[self.i] in b".eE+-xXabcdefABCDEF"):
            if self.d[self.i] in b"+-" and self.d[self.i - 1] not in b"eE":
                break
            self.i += 1
        t = self.d[j:self.i].decode("ascii")
        try:
            v = float(t) if not t.lower().startswith(("0x", "-0x")) else float(int(t, 16))
        except ValueError:
            self.err("bad number " + t)
        return int(v) if v == int(v) and "." not in t and "e" not in t.lower() else v

    def value(self):
        self.ws()
        c = self.d[self.i:self.i + 1]
        if c in (b'"', b"'"):
            return self.string()
        if c == b"{":
            return self.table()
        if c == b"-" or c.isdigit():
            return self.number()
        nm = self.name()
        if nm == "true":
            return True
        if nm == "false":
            return False
        if nm == "nil":
            return None
        self.err("unexpected " + nm)

    def table(self):
        self.i += 1
        t = {}
        k = 1
        while True:
            self.ws()
            if self.d[self.i:self.i + 1] == b"}":
                self.i += 1
                return t
            if self.d[self.i:self.i + 1] == b"[":
                self.i += 1
                key = self.value()
                self.ws()
                if self.d[self.i:self.i + 1] != b"]":
                    self.err("] expected")
                self.i += 1
                self.ws()
                if self.d[self.i:self.i + 1] != b"=":
                    self.err("= expected")
                self.i += 1
                val = self.value()
                if isinstance(key, float) and key == int(key):
                    key = int(key)
                if key in t:
                    self.err("duplicate key " + repr(key))
                t[key] = val
            else:
                save = self.i
                if chr(self.d[self.i]).isalpha() or self.d[self.i] == ord("_"):
                    nm = self.name()
                    self.ws()
                    if self.d[self.i:self.i + 1] == b"=" and self.d[self.i + 1:self.i + 2] != b"=":
                        self.i += 1
                        t[nm] = self.value()
                        nm = None
                    else:
                        self.i = save
                        nm = None
                        t[k] = self.value()
                        k += 1
                else:
                    t[k] = self.value()
                    k += 1
            self.ws()
            c = self.d[self.i:self.i + 1]
            if c in (b",", b";"):
                self.i += 1
            elif c != b"}":
                self.err(", or } expected")

    def file(self):
        out = {}
        while True:
            self.ws()
            if self.i >= self.n:
                return out
            nm = self.name()
            self.ws()
            if self.d[self.i:self.i + 1] != b"=":
                self.err("= expected after " + nm)
            self.i += 1
            out[nm] = self.value()


def load(path):
    data = open(path, "rb").read()
    if data.startswith(b"\xef\xbb\xbf"):
        raise LuaError("file starts with a BOM")
    return Parser(data).file()


def leaves(obj, path=()):
    if isinstance(obj, dict):
        if not obj:
            yield path, {}
        for k, v in obj.items():
            yield from leaves(v, path + (k,))
    else:
        yield path, obj


def main():
    sys.stdout.reconfigure(encoding="utf-8", errors="backslashreplace")
    orig_path, saved_path = sys.argv[1], sys.argv[2]
    a = load(orig_path)
    b = load(saved_path)
    print(f"  parsed: original {len(a.get('TRP3_Profiles', {}))} profiles, saved {len(b.get('TRP3_Profiles', {}))} profiles")
    if len(sys.argv) < 4:
        return 0
    spec = json.load(open(sys.argv[3], encoding="utf-8"))
    fails = 0

    def fail(msg):
        nonlocal fails
        fails += 1
        print("  FAIL " + msg)

    pa, pb = a["TRP3_Profiles"], b["TRP3_Profiles"]
    for d in spec["deleted"]:
        if d in pb:
            fail(f"deleted profile {d} still present")
    for nid in spec["new"]:
        if nid not in pb:
            fail(f"new profile {nid} missing")
        else:
            src = dict(pa[spec["newFrom"]])
            got = dict(pb[nid])
            if got.get("profileName") != spec["newName"]:
                fail(f"new profile name {got.get('profileName')!r}")
            src.pop("profileName", None)
            got.pop("profileName", None)
            if src != got:
                fail("new profile differs from its source")
    expected = {}
    for e in spec["expect"]:
        expected[tuple(e["path"])] = e["value"]

    def get(root, path):
        cur = root
        for k in path:
            if not isinstance(cur, dict) or k not in cur:
                return ABSENT
            cur = cur[k]
        return cur

    for path, val in expected.items():
        got = get(b, path)
        if got != val:
            shown = got if got is ABSENT else repr(got)[:120]
            fail(f"{'/'.join(map(str, path))}: expected {repr(val)[:120]}, got {shown}")

    skip = set(spec["new"]) | set(spec["deleted"])
    la = dict(leaves(a))
    lb = dict(leaves(b))
    unexpected = 0
    for path in set(la) | set(lb):
        if len(path) >= 2 and path[0] == "TRP3_Profiles" and path[1] in skip:
            continue
        va, vb = la.get(path, ABSENT), lb.get(path, ABSENT)
        if va == vb:
            continue
        if any(path[:len(p)] == p for p in expected):
            continue
        if path in expected:
            continue
        if (len(path) == 5 and path[0] == "TRP3_Profiles" and path[1] in spec["changed"] and path[4] == "v"
                and isinstance(va, (int, float)) and vb == va + 1):
            continue
        # an expected path that replaced an empty table shows up as the old {} leaf
        if va == {} and any(p[:len(path)] == path for p in expected):
            continue
        unexpected += 1
        if unexpected <= 15:
            fail(f"unexpected difference at {'/'.join(map(str, path))}: {repr(va)[:80]} -> {repr(vb)[:80]}")
    print(f"  {len(expected)} expected values checked, {unexpected} unexpected differences")
    print("  VERIFY OK" if fails == 0 else f"  VERIFY: {fails} FAILED")
    return 1 if fails else 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except LuaError as x:
        print("  FAIL parse error: " + str(x))
        sys.exit(2)

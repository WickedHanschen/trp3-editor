// Profile import/export in Total RP 3's own export format (Total RP 3 3.5+):
//   -----BEGIN TRP3 PROFILE-----
//   Name: ...            (headers)
//
//   base64( deflate( CBOR( [ addonVersion, profileID, profileData ] ) ) )
//   -----END TRP3 PROFILE-----
// A character profile exported here can be pasted in game (Profiles → Create → Import profile).
// Companion profiles use the label "TRP3 COMPANION PROFILE": Total RP 3 has no companion import,
// so only this editor reads them. A file may hold several blocks.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Trp3Editor
{
    public sealed class AddonInfo
    {
        public int Version;              // Total RP 3's internal version number (Globals.version), compared by the game on import
        public string Display = "";      // e.g. 3.5.7
        public string Flavor;            // "Retail", "Forever" or null (what the game writes in the Flavor header)

        /// <summary>Reads the installed Total RP 3 of a game folder (e.g. ...\_retail_). Missing files give empty values.</summary>
        public static AddonInfo Read(string flavorDir, string flavorFolderName)
        {
            var a = new AddonInfo();
            var dir = Fs.Find(flavorDir ?? "", false, Wow.AddonDir) ?? Path.Combine(flavorDir ?? "", "Interface", "AddOns", "totalRP3");
            string gameType = null;
            try
            {
                var toc = Fs.Child(dir, "totalRP3.toc", false) ?? Path.Combine(dir, "totalRP3.toc");
                if (File.Exists(toc))
                    foreach (var l in File.ReadLines(toc))
                    {
                        var m = Regex.Match(l, "^## Version:\\s*(.+?)\\s*$"); if (m.Success) a.Display = m.Groups[1].Value;
                        m = Regex.Match(l, "^## X-GameType:\\s*(\\S+)"); if (m.Success) gameType = m.Groups[1].Value;
                    }
                var g = Fs.Find(dir, true, "Core", "Globals.lua") ?? Path.Combine(dir, "Core", "Globals.lua");
                if (File.Exists(g))
                    foreach (var l in File.ReadLines(g))
                    {
                        var m = Regex.Match(l, "^\\s*version\\s*=\\s*(\\d+)\\s*,");
                        if (m.Success) { a.Version = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); break; }
                    }
            }
            catch { }
            if (gameType == "Standard") a.Flavor = "Retail";
            else if (gameType == "Camelot") a.Flavor = "Forever";
            else if (gameType == null && string.Equals(flavorFolderName, "_retail_", StringComparison.OrdinalIgnoreCase)) a.Flavor = "Retail";
            return a;
        }
    }

    /// <summary>One profile found in an import text.</summary>
    public sealed class ImportItem
    {
        public string Kind;          // char | comp
        public string Name = "";
        public string SourceId = "";
        public int Version; public string AddonVersion = "", Flavor = "", Exported = "";
        public LNode Data;           // the profile table (profileName, player / data, PE)
        public string Problem;       // null = can be imported
    }

    public static class Exchange
    {
        public const string CharLabel = "TRP3 PROFILE";
        public const string CompLabel = "TRP3 COMPANION PROFILE";
        const int MaxDepth = 40;
        const int MaxBytes = 32 * 1024 * 1024;

        // ================================================================== export
        /// <summary>The profile as it is now (unsaved changes included), as a table.</summary>
        public static LNode CurrentTable(Profile p)
        {
            var lines = TrpFile.CurrentLines(p);
            int end;
            return Lua.ParseTable(lines, 0, out end);
        }

        /// <summary>What is shared: profileName + player (characters) or profileName + data + PE (companions). Notes and links stay here.</summary>
        public static LNode SharedPart(Profile p)
        {
            var full = CurrentTable(p);
            var o = LNode.Table();
            o.Set("profileName", LNode.Str(p.Name ?? ""));
            if (p.Comp)
            {
                foreach (var k in new[] { "data", "PE" }) { var n = full.Get(k); if (n != null && n.IsTable) o.Set(k, n.Clone()); }
            }
            else
            {
                var pl = full.Get("player");
                o.Set("player", pl != null && pl.IsTable ? pl.Clone() : LNode.Table());
            }
            return o;
        }

        public static string Export(IEnumerable<Profile> profiles, AddonInfo addon, DateTime when)
        {
            var blocks = new List<string>();
            foreach (var p in profiles)
            {
                var data = SharedPart(p);
                var pack = new List<object> { (long)addon.Version, p.Id, data };
                var bytes = Deflate(Cbor.Encode(pack));
                var headers = new List<KeyValuePair<string, string>> {
                    new KeyValuePair<string, string>("Name", OneLine(p.Name)),
                    new KeyValuePair<string, string>("Exported", when.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                    new KeyValuePair<string, string>("AddOn-Version", addon.Display),
                    new KeyValuePair<string, string>("Flavor", addon.Flavor),
                };
                blocks.Add(Pem(p.Comp ? CompLabel : CharLabel, bytes, headers));
            }
            return string.Join("\n\n", blocks);
        }

        static string OneLine(string s) { return Regex.Replace(s ?? "", "[\\r\\n]+", " ").Trim(); }

        static string Pem(string label, byte[] data, List<KeyValuePair<string, string>> headers)
        {
            var o = new List<string> { "-----BEGIN " + label + "-----" };
            foreach (var h in headers) if (!string.IsNullOrEmpty(h.Value)) o.Add(h.Key + ": " + h.Value);
            o.Add("");
            var b64 = Convert.ToBase64String(data);
            for (int i = 0; i < b64.Length; i += 78) o.Add(b64.Substring(i, Math.Min(78, b64.Length - i)));
            o.Add("-----END " + label + "-----");
            return string.Join("\n", o);
        }

        public static byte[] Deflate(byte[] data)
        {
            using (var ms = new MemoryStream())
            {
                using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true)) ds.Write(data, 0, data.Length);
                return ms.ToArray();
            }
        }

        /// <summary>Raw deflate (what the game writes), zlib or gzip.</summary>
        public static byte[] Inflate(byte[] data)
        {
            int skip = 0; bool gzip = false;
            if (data.Length >= 2 && data[0] == 0x1f && data[1] == 0x8b) gzip = true;
            else if (data.Length >= 2 && (data[0] & 0x0f) == 8 && ((data[0] << 8) | data[1]) % 31 == 0) skip = 2;   // zlib header
            using (var src = new MemoryStream(data, skip, data.Length - skip))
            using (Stream z = gzip ? (Stream)new GZipStream(src, CompressionMode.Decompress) : new DeflateStream(src, CompressionMode.Decompress))
            using (var o = new MemoryStream())
            {
                var buf = new byte[65536]; int n;
                while ((n = z.Read(buf, 0, buf.Length)) > 0)
                {
                    o.Write(buf, 0, n);
                    if (o.Length > MaxBytes) throw new InvalidDataException("the data is too large");
                }
                return o.ToArray();
            }
        }

        // ================================================================== import
        static readonly Regex ReBlock = new Regex("-----BEGIN ([^-\\n]+)-----\\s+(.*?)\\s+-----END \\1-----", RegexOptions.Singleline | RegexOptions.Compiled);

        public static List<ImportItem> Read(string text)
        {
            var items = new List<ImportItem>();
            text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            foreach (Match m in ReBlock.Matches(text))
            {
                var label = m.Groups[1].Value.Trim();
                var it = new ImportItem { Kind = label == CompLabel ? "comp" : "char" };
                items.Add(it);
                if (label != CharLabel && label != CompLabel) { it.Problem = "Not a Total RP 3 profile (\"" + label + "\")."; continue; }
                var body = m.Groups[2].Value;
                string head = "", data = body;
                int sp = body.IndexOf("\n\n", StringComparison.Ordinal);
                if (sp >= 0) { head = body.Substring(0, sp + 1); data = body.Substring(sp + 2); }
                foreach (Match h in Regex.Matches(head, "([\\w\\-]+):[ \\t]*(.*?)\\n"))
                {
                    var k = h.Groups[1].Value; var v = h.Groups[2].Value.Trim();
                    if (k == "Name") it.Name = v; else if (k == "Flavor") it.Flavor = v;
                    else if (k == "AddOn-Version") it.AddonVersion = v; else if (k == "Exported") it.Exported = v;
                }
                if (it.Flavor == "") it.Flavor = "Retail";   // as Total RP 3 does: exports without a flavor came from Retail
                try
                {
                    var raw = Convert.FromBase64String(Regex.Replace(data, "\\s+", ""));
                    var pack = Cbor.Decode(Inflate(raw)) as List<object>;
                    if (pack == null || pack.Count < 3) throw new InvalidDataException("unexpected content");
                    var ver = pack[0]; it.Version = ver is long ? (int)(long)ver : ver is double ? (int)(double)ver : 0;
                    it.SourceId = pack[1] as string ?? "";
                    var t = ToNode(pack[2], 0);
                    if (t == null || !t.IsTable) throw new InvalidDataException("the profile is not a table");
                    var nm = t.GetStr("profileName");
                    if (!string.IsNullOrWhiteSpace(nm)) it.Name = nm;
                    if (it.Kind == "char")
                    {
                        var pl = t.Get("player");
                        if (pl == null || !pl.IsTable || pl.Get("characteristics") == null || !pl.Get("characteristics").IsTable)
                            throw new InvalidDataException("it has no character data");
                        it.Data = LNode.Table();
                        it.Data.Set("player", pl);
                    }
                    else
                    {
                        var d = t.Get("data");
                        if (d == null || !d.IsTable) throw new InvalidDataException("it has no companion data");
                        it.Data = LNode.Table();
                        it.Data.Set("data", d);
                        var pe = t.Get("PE");
                        it.Data.Set("PE", pe != null && pe.IsTable ? pe : LNode.Make("v", 1));
                    }
                    if (string.IsNullOrWhiteSpace(it.Name)) it.Name = "Imported profile";
                }
                catch (Exception x)
                {
                    it.Problem = "Cannot read this profile: " + x.Message + ".";
                }
            }
            if (items.Count == 0 && Regex.IsMatch(text, "\\^1\\^T"))
                items.Add(new ImportItem { Kind = "char", Name = "(older Total RP 3 export)", Problem = "This is the format of older Total RP 3 versions, which the editor cannot read. Import it in game, or export it again with a current Total RP 3." });
            return items;
        }

        /// <summary>CBOR value → Lua table node. Arrays become [1], [2]... keys; null values are dropped.</summary>
        static LNode ToNode(object v, int depth)
        {
            if (depth > MaxDepth) throw new InvalidDataException("the tables are nested too deeply");
            if (v == null) return null;
            if (v is string) return LNode.Str((string)v);
            if (v is bool) return LNode.Bool((bool)v);
            if (v is long) return LNode.Num((long)v);
            if (v is double)
            {
                var d = (double)v;
                if (double.IsNaN(d) || double.IsInfinity(d)) throw new InvalidDataException("a number is not valid");
                return LNode.Num(d);
            }
            var t = LNode.Table();
            var list = v as List<object>;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++) { var c = ToNode(list[i], depth + 1); if (c != null) t.Items.Add(Item((double)(i + 1), c)); }
                return t;
            }
            var map = v as List<KeyValuePair<object, object>>;
            if (map != null)
            {
                foreach (var kv in map)
                {
                    object key = kv.Key;
                    if (key is long) key = (double)(long)key;
                    else if (key is double) { if ((double)key != Math.Floor((double)key)) throw new InvalidDataException("a table key is not valid"); }
                    else if (!(key is string)) throw new InvalidDataException("a table key is not valid");
                    var c = ToNode(kv.Value, depth + 1);
                    if (c == null) continue;
                    if (t.FindItem(key) != null) throw new InvalidDataException("a table has the same key twice");
                    t.Items.Add(Item(key, c));
                }
                return t;
            }
            throw new InvalidDataException("unexpected value");
        }

        static LItem Item(object key, LNode val) { return new LItem { KeyRaw = Lua.MakeKey(key), Key = key, Val = val }; }

        /// <summary>A new, unsaved profile from an imported item.</summary>
        public static Profile MakeProfile(ImportItem it, string newId, string name)
        {
            var root = LNode.Table();
            root.Set("profileName", LNode.Str(name));
            foreach (var x in it.Data.Items) root.Items.Add(x.Clone());
            if (it.Kind == "comp") root.Set("links", LNode.Table());
            var lines = Lua.SerWithLines("[\"" + newId + "\"] = {", root);
            var p = TrpFile.ReadProfile(lines, 0, lines.Count - 1, newId, it.Kind);
            p.IsNew = true; p.SourceName = "imported \"" + it.Name + "\"";
            return p;
        }
    }

    // ====================================================================== CBOR (RFC 8949), the subset Lua values need
    public static class Cbor
    {
        // ---------- encode: LNode tables, strings, numbers, booleans, List<object> (arrays)
        public static byte[] Encode(object v)
        {
            using (var ms = new MemoryStream()) { Write(ms, v); return ms.ToArray(); }
        }

        static void Head(Stream s, int major, ulong n)
        {
            int m = major << 5;
            if (n < 24) s.WriteByte((byte)(m | (int)n));
            else if (n <= 0xff) { s.WriteByte((byte)(m | 24)); s.WriteByte((byte)n); }
            else if (n <= 0xffff) { s.WriteByte((byte)(m | 25)); BE(s, n, 2); }
            else if (n <= 0xffffffff) { s.WriteByte((byte)(m | 26)); BE(s, n, 4); }
            else { s.WriteByte((byte)(m | 27)); BE(s, n, 8); }
        }
        static void BE(Stream s, ulong n, int bytes) { for (int i = bytes - 1; i >= 0; i--) s.WriteByte((byte)(n >> (8 * i))); }

        static void Num(Stream s, double d)
        {
            if (d == Math.Floor(d) && Math.Abs(d) <= 9007199254740992.0)
            {
                long l = (long)d;
                if (l >= 0) Head(s, 0, (ulong)l); else Head(s, 1, (ulong)(-1 - l));
                return;
            }
            s.WriteByte(0xfb);
            BE(s, (ulong)BitConverter.DoubleToInt64Bits(d), 8);
        }

        static void Str(Stream s, string v)
        {
            var b = Encoding.UTF8.GetBytes(v ?? "");
            Head(s, 3, (ulong)b.Length); s.Write(b, 0, b.Length);
        }

        static void Write(Stream s, object v)
        {
            if (v is string) { Str(s, (string)v); return; }
            if (v is long) { Num(s, (long)v); return; }
            if (v is int) { Num(s, (int)v); return; }
            if (v is double) { Num(s, (double)v); return; }
            if (v is bool) { s.WriteByte((byte)((bool)v ? 0xf5 : 0xf4)); return; }
            var list = v as List<object>;
            if (list != null) { Head(s, 4, (ulong)list.Count); foreach (var x in list) Write(s, x); return; }
            var n = v as LNode;
            if (n != null) { Node(s, n); return; }
            throw new ArgumentException("cannot encode " + (v == null ? "null" : v.GetType().Name));
        }

        static void Node(Stream s, LNode n)
        {
            switch (n.Kind)
            {
                case LKind.Str: Str(s, n.S); return;
                case LKind.Num: Num(s, n.N); return;
                case LKind.Bool: s.WriteByte((byte)(n.B ? 0xf5 : 0xf4)); return;
            }
            // a table: a map; array items (no key in the file) get the keys 1, 2, 3...
            Head(s, 5, (ulong)n.Items.Count);
            int idx = 0;
            foreach (var it in n.Items)
            {
                if (it.KeyRaw == null) Num(s, ++idx);
                else if (it.Key is string) Str(s, (string)it.Key);
                else Num(s, Convert.ToDouble(it.Key, CultureInfo.InvariantCulture));
                Node(s, it.Val);
            }
        }

        // ---------- decode: string, long, double, bool, null, List<object>, List<KeyValuePair<object,object>>
        public static object Decode(byte[] data)
        {
            int pos = 0; int count = 0;
            var v = Read(data, ref pos, 0, ref count);
            return v;
        }

        static ulong Arg(byte[] d, ref int p, int info)
        {
            if (info < 24) return (ulong)info;
            int n = info == 24 ? 1 : info == 25 ? 2 : info == 26 ? 4 : info == 27 ? 8 : -1;
            if (n < 0) throw new InvalidDataException("unsupported data");
            if (p + n > d.Length) throw new InvalidDataException("the data is cut short");
            ulong r = 0; for (int i = 0; i < n; i++) r = (r << 8) | d[p++];
            return r;
        }

        static readonly object Break = new object();

        static object Read(byte[] d, ref int p, int depth, ref int count)
        {
            if (depth > 64) throw new InvalidDataException("the data is nested too deeply");
            if (++count > 2000000) throw new InvalidDataException("the data is too large");
            if (p >= d.Length) throw new InvalidDataException("the data is cut short");
            int b = d[p++]; int major = b >> 5, info = b & 31;
            switch (major)
            {
                case 0: { var u = Arg(d, ref p, info); if (u > long.MaxValue) return (double)u; return (long)u; }
                case 1: { var u = Arg(d, ref p, info); if (u > long.MaxValue) return -1.0 - u; return -1 - (long)u; }
                case 2:
                case 3:
                    {
                        byte[] bytes;
                        if (info == 31)
                        {
                            var ms = new MemoryStream();
                            while (true)
                            {
                                if (p >= d.Length) throw new InvalidDataException("the data is cut short");
                                if (d[p] == 0xff) { p++; break; }
                                var part = Read(d, ref p, depth + 1, ref count) as string;
                                if (part == null) throw new InvalidDataException("unsupported data");
                                var pb = Encoding.UTF8.GetBytes(part); ms.Write(pb, 0, pb.Length);
                            }
                            bytes = ms.ToArray();
                        }
                        else
                        {
                            var n = Arg(d, ref p, info);
                            if (n > (ulong)(d.Length - p)) throw new InvalidDataException("the data is cut short");
                            bytes = new byte[n]; Array.Copy(d, p, bytes, 0, (int)n); p += (int)n;
                        }
                        try { return new UTF8Encoding(false, true).GetString(bytes); }
                        catch (DecoderFallbackException) { throw new InvalidDataException("a text is not valid UTF-8"); }
                    }
                case 4:
                    {
                        var list = new List<object>();
                        if (info == 31) { while (true) { var x = Read(d, ref p, depth + 1, ref count); if (x == Break) break; list.Add(x); } }
                        else { var n = Arg(d, ref p, info); if (n > (ulong)(d.Length - p)) throw new InvalidDataException("the data is cut short"); for (ulong i = 0; i < n; i++) list.Add(Read(d, ref p, depth + 1, ref count)); }
                        if (list.Contains(Break)) throw new InvalidDataException("unexpected end marker");
                        return list;
                    }
                case 5:
                    {
                        var map = new List<KeyValuePair<object, object>>();
                        if (info == 31)
                        {
                            while (true)
                            {
                                var k = Read(d, ref p, depth + 1, ref count); if (k == Break) break;
                                map.Add(new KeyValuePair<object, object>(k, Read(d, ref p, depth + 1, ref count)));
                            }
                        }
                        else
                        {
                            var n = Arg(d, ref p, info);
                            if (n > (ulong)(d.Length - p)) throw new InvalidDataException("the data is cut short");
                            for (ulong i = 0; i < n; i++) { var k = Read(d, ref p, depth + 1, ref count); map.Add(new KeyValuePair<object, object>(k, Read(d, ref p, depth + 1, ref count))); }
                        }
                        if (map.Any(kv => kv.Key == Break || kv.Value == Break)) throw new InvalidDataException("unexpected end marker");
                        return map;
                    }
                case 6: Arg(d, ref p, info); return Read(d, ref p, depth + 1, ref count);   // tag: ignored
                default:
                    switch (info)
                    {
                        case 20: return false;
                        case 21: return true;
                        case 22: case 23: return null;
                        case 25: { var h = (int)Arg(d, ref p, 25); return Half(h); }
                        case 26: { var u = (uint)Arg(d, ref p, 26); return (double)BitConverter.ToSingle(BitConverter.GetBytes(u), 0); }
                        case 27: { var u = Arg(d, ref p, 27); return BitConverter.Int64BitsToDouble((long)u); }
                        case 31: return Break;
                        default: throw new InvalidDataException("unsupported data");
                    }
            }
        }

        static double Half(int h)
        {
            int exp = (h >> 10) & 0x1f, mant = h & 0x3ff;
            double v = exp == 0 ? mant * Math.Pow(2, -24) : exp != 31 ? (mant + 1024) * Math.Pow(2, exp - 25) : mant == 0 ? double.PositiveInfinity : double.NaN;
            return (h & 0x8000) != 0 ? -v : v;
        }
    }
}

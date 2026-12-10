// Line-based reader/writer for WoW SavedVariables files (one entry per line, no indentation).
// Every scalar keeps its original text, so a block that is read and written back unchanged
// is byte-identical to the original.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Trp3Editor
{
    public enum LKind { Str, Num, Bool, Tbl }

    public sealed class LItem
    {
        public string KeyRaw;   // null for array items
        public object Key;      // string or double
        public LNode Val;
        public LItem Clone() { return new LItem { KeyRaw = KeyRaw, Key = Key, Val = Val.Clone() }; }
    }

    public sealed class LNode
    {
        public LKind Kind;
        public string Raw;
        public string S;
        public double N;
        public bool B;
        public List<LItem> Items;
        public string CloseRaw = "},";

        public static LNode Str(string v) { return new LNode { Kind = LKind.Str, Raw = Lua.Encode(v), S = v }; }
        public static LNode Num(double v) { return new LNode { Kind = LKind.Num, Raw = Lua.FormatNum(v), N = v }; }
        public static LNode Bool(bool v) { return new LNode { Kind = LKind.Bool, Raw = v ? "true" : "false", B = v }; }
        public static LNode Table() { return new LNode { Kind = LKind.Tbl, Items = new List<LItem>() }; }

        public bool IsTable { get { return Kind == LKind.Tbl; } }

        public LNode Clone()
        {
            var c = new LNode { Kind = Kind, Raw = Raw, S = S, N = N, B = B, CloseRaw = CloseRaw };
            if (Items != null) c.Items = Items.Select(i => i.Clone()).ToList();
            return c;
        }

        /// <summary>Value as a plain object: string, double, bool or null (tables).</summary>
        public object Value
        {
            get
            {
                switch (Kind)
                {
                    case LKind.Str: return S;
                    case LKind.Num: return N;
                    case LKind.Bool: return B;
                    default: return null;
                }
            }
        }

        public LItem FindItem(object key)
        {
            if (Items == null) return null;
            foreach (var it in Items) if (it.KeyRaw != null && Lua.KeyEquals(it.Key, key)) return it;
            return null;
        }
        public LNode Get(object key) { var it = FindItem(key); return it == null ? null : it.Val; }
        public string GetStr(object key)
        {
            var n = Get(key);
            if (n == null || n.IsTable) return null;
            return n.Kind == LKind.Str ? n.S : n.Raw;
        }
        public double? GetNum(object key) { var n = Get(key); return n != null && n.Kind == LKind.Num ? (double?)n.N : null; }
        public bool? GetBool(object key) { var n = Get(key); return n != null && n.Kind == LKind.Bool ? (bool?)n.B : null; }

        public void Set(object key, LNode node)
        {
            var it = FindItem(key);
            if (it != null) it.Val = node;
            else Items.Add(new LItem { KeyRaw = Lua.MakeKey(key), Key = key, Val = node });
        }
        public void SetStr(object key, string v)
        {
            var c = Get(key);
            if (c != null && c.Kind == LKind.Str && c.S == v) return;
            Set(key, Str(v));
        }
        public void SetNum(object key, double v)
        {
            var c = Get(key);
            if (c != null && c.Kind == LKind.Num && c.N == v) return;
            Set(key, Num(v));
        }
        public void SetBool(object key, bool v)
        {
            var c = Get(key);
            if (c != null && c.Kind == LKind.Bool && c.B == v) return;
            Set(key, Bool(v));
        }
        public void Remove(object key)
        {
            var it = FindItem(key);
            if (it != null) Items.Remove(it);
        }
        public List<LItem> ArrayItems() { return Items == null ? new List<LItem>() : Items.Where(i => i.KeyRaw == null).ToList(); }
        public List<LItem> KeyedItems() { return Items == null ? new List<LItem>() : Items.Where(i => i.KeyRaw != null).ToList(); }

        /// <summary>Builds a table from key/value pairs (string, double/int, bool), in order.</summary>
        public static LNode Make(params object[] kv)
        {
            var t = Table();
            for (int i = 0; i + 1 < kv.Length; i += 2)
            {
                var k = kv[i]; var v = kv[i + 1];
                if (v == null) continue;
                if (v is string) t.Set(k, Str((string)v));
                else if (v is bool) t.Set(k, Bool((bool)v));
                else t.Set(k, Num(Convert.ToDouble(v, CultureInfo.InvariantCulture)));
            }
            return t;
        }
    }

    public sealed class LuaException : Exception { public LuaException(string m) : base(m) { } }

    public static class Lua
    {
        public const string NL = "\r\n";
        static readonly Regex ReKTbl = new Regex("^(\\[(?:\"(?:[^\"\\\\]|\\\\.)*\"|-?\\d+)\\]) = \\{$", RegexOptions.Compiled);
        static readonly Regex ReKVal = new Regex("^(\\[(?:\"(?:[^\"\\\\]|\\\\.)*\"|-?\\d+)\\]) = (.*),$", RegexOptions.Compiled);
        static readonly Regex ReStr = new Regex("^\"(?:[^\"\\\\]|\\\\.)*\"$", RegexOptions.Compiled);
        static readonly Regex ReNum = new Regex("^-?\\d+(\\.\\d+)?(e[-+]?\\d+)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // ------------------------------------------------------------------ strings
        public static string Decode(string raw)
        {
            var s = raw.Substring(1, raw.Length - 2);
            var sb = new StringBuilder(s.Length);
            // Lua's \ddd escapes are bytes: consecutive ones can form one UTF-8 character (\195\160 = "à")
            var pend = new List<byte>();
            Action flush = () =>
            {
                if (pend.Count == 0) return;
                var arr = pend.ToArray(); pend.Clear();
                try { sb.Append(new UTF8Encoding(false, true).GetString(arr)); }
                catch (DecoderFallbackException) { foreach (var b in arr) sb.Append((char)b); }
            };
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length && s[i + 1] >= '0' && s[i + 1] <= '9')
                {
                    var d = new StringBuilder();
                    while (d.Length < 3 && i + 1 < s.Length && s[i + 1] >= '0' && s[i + 1] <= '9') d.Append(s[++i]);
                    int code = int.Parse(d.ToString(), CultureInfo.InvariantCulture);
                    if (code > 255) { flush(); sb.Append((char)code); } else pend.Add((byte)code);
                    continue;
                }
                flush();
                if (c != '\\') { sb.Append(c); continue; }
                if (++i >= s.Length) break;
                char n = s[i];
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case '\\': sb.Append('\\'); break;
                    case '"': sb.Append('"'); break;
                    case '\'': sb.Append('\''); break;
                    case 'a': sb.Append('\a'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'v': sb.Append('\v'); break;
                    case '\n': sb.Append('\n'); break;
                    default: sb.Append(n); break;
                }
            }
            flush();
            return sb.ToString();
        }

        public static string Encode(string v)
        {
            var s = (v ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            var sb = new StringBuilder(s.Length + 2).Append('"');
            foreach (char ch in s)
            {
                if (ch == '\\') sb.Append("\\\\");
                else if (ch == '"') sb.Append("\\\"");
                else if (ch == '\n') sb.Append("\\n");
                else if (ch < 32 || ch == 127) sb.Append('\\').Append(((int)ch).ToString("000", CultureInfo.InvariantCulture));
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        public static string FormatNum(double v)
        {
            if (v == Math.Floor(v) && Math.Abs(v) < 1e15) return ((long)v).ToString(CultureInfo.InvariantCulture);
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        public static bool KeyEquals(object a, object b)
        {
            if (a is string && b is string) return string.Equals((string)a, (string)b, StringComparison.Ordinal);
            if (a is double && b is double) return (double)a == (double)b;
            if (a is double && b is int) return (double)a == (int)b;
            if (a is int && b is double) return (int)a == (double)b;
            if (a is int && b is int) return (int)a == (int)b;
            return false;
        }

        public static string MakeKey(object k)
        {
            if (k is string) return "[" + Encode((string)k) + "]";
            return "[" + FormatNum(Convert.ToDouble(k, CultureInfo.InvariantCulture)) + "]";
        }

        static object ParseKey(string kr)
        {
            if (kr[1] == '"') return Decode(kr.Substring(1, kr.Length - 2));
            return double.Parse(kr.Substring(1, kr.Length - 2), CultureInfo.InvariantCulture);
        }

        static LNode ParseScalar(string raw)
        {
            if (raw.Length > 0 && raw[0] == '"' && ReStr.IsMatch(raw)) return new LNode { Kind = LKind.Str, Raw = raw, S = Decode(raw) };
            if (raw == "true" || raw == "false") return new LNode { Kind = LKind.Bool, Raw = raw, B = raw == "true" };
            if (ReNum.IsMatch(raw)) return new LNode { Kind = LKind.Num, Raw = raw, N = double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture) };
            throw new LuaException("unrecognized value: " + Cut(raw, 60));
        }

        static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, n); }

        // ------------------------------------------------------------------ structure
        public static bool IsClose(string l) { return l == "}" || l == "},"; }

        public static int BlockEnd(IList<string> lines, int start)
        {
            int d = 0;
            for (int i = start; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.EndsWith("{", StringComparison.Ordinal)) d++;
                else if (IsClose(l)) d--;
                if (d == 0) return i;
            }
            throw new LuaException("unbalanced block at line " + (start + 1));
        }

        /// <summary>Direct child of the block opened at line s and closed at e: exact line or prefix match.</summary>
        public static int FindChild(IList<string> lines, int s, int e, string exact, string prefix)
        {
            int d = 0;
            for (int i = s + 1; i < e; i++)
            {
                var l = lines[i];
                if (d == 0)
                {
                    if (exact != null && l == exact) return i;
                    if (prefix != null && l.StartsWith(prefix, StringComparison.Ordinal)) return i;
                }
                if (l.EndsWith("{", StringComparison.Ordinal)) d++;
                else if (IsClose(l)) d--;
            }
            return -1;
        }

        public static LNode ParseTable(IList<string> lines, int start, out int end)
        {
            var node = LNode.Table();
            for (int i = start + 1; i < lines.Count; i++)
            {
                var l = lines[i];
                Match m;
                if (IsClose(l)) { node.CloseRaw = l; end = i; return node; }
                if (l == "{")
                {
                    int e; var sub = ParseTable(lines, i, out e);
                    node.Items.Add(new LItem { Val = sub }); i = e; continue;
                }
                if ((m = ReKTbl.Match(l)).Success)
                {
                    int e; var sub = ParseTable(lines, i, out e);
                    node.Items.Add(new LItem { KeyRaw = m.Groups[1].Value, Key = ParseKey(m.Groups[1].Value), Val = sub }); i = e; continue;
                }
                if ((m = ReKVal.Match(l)).Success)
                {
                    node.Items.Add(new LItem { KeyRaw = m.Groups[1].Value, Key = ParseKey(m.Groups[1].Value), Val = ParseScalar(m.Groups[2].Value) });
                    continue;
                }
                if (l.EndsWith(",", StringComparison.Ordinal)) { node.Items.Add(new LItem { Val = ParseScalar(l.Substring(0, l.Length - 1)) }); continue; }
                throw new LuaException("unrecognized line " + (i + 1) + ": " + Cut(l, 80));
            }
            throw new LuaException("block not closed");
        }

        static void SerTable(string header, LNode node, List<string> outp)
        {
            outp.Add(header);
            foreach (var it in node.Items)
            {
                var kp = it.KeyRaw != null ? it.KeyRaw + " = " : "";
                if (it.Val.IsTable) SerTable(kp + "{", it.Val, outp);
                else outp.Add(kp + it.Val.Raw + ",");
            }
            outp.Add(node.CloseRaw ?? "},");
        }

        public static List<string> SerBlockLines(string key, LNode node)
        {
            var o = new List<string>();
            SerTable("[\"" + key + "\"] = {", node, o);
            return o;
        }
        public static string SerBlock(string key, LNode node) { return string.Join(NL, SerBlockLines(key, node)); }
        /// <summary>Serializes a table under any header line (e.g. "TRP3_Notes = {"); the closing line is the node's own.</summary>
        public static List<string> SerWithLines(string header, LNode node) { var o = new List<string>(); SerTable(header, node, o); return o; }
        public static string SerWith(string header, LNode node) { return string.Join(NL, SerWithLines(header, node)); }

        public static bool TryParseKeyLine(string line, out object key)
        {
            key = null;
            var m = ReKTbl.Match(line);
            if (!m.Success) return false;
            key = ParseKey(m.Groups[1].Value);
            return true;
        }

        // ------------------------------------------------------------------ validator (same rules as validate.ps1)
        static readonly string VStr = "\"(?:[^\"\\\\]|\\\\.)*\"";
        static readonly string VKey = "\\[(?:" + VStr + "|-?\\d+)\\]";
        static readonly string VScalar = "(?:true|false|-?\\d+(?:\\.\\d+)?(?:e[-+]?\\d+)?|" + VStr + ")";
        static readonly Regex[] VPatterns = new[] {
            "^$", "^\\{$", "^\\},?$",
            "^" + VKey + " = \\{$",
            "^" + VKey + " = " + VScalar + ",$",
            "^" + VScalar + ",$",
            "^[A-Za-z_][A-Za-z0-9_]* = \\{$",
            "^[A-Za-z_][A-Za-z0-9_]* = " + VScalar + "$",
            "^[A-Za-z_][A-Za-z0-9_]* = nil$",
        }.Select(p => new Regex(p, RegexOptions.IgnoreCase | RegexOptions.Compiled)).ToArray();
        public static readonly Regex ProfileNameLine = new Regex("^\\[\"profileName\"\\] = (" + VStr + "),$", RegexOptions.Compiled);

        public sealed class Validation
        {
            public bool Ok; public int Lines; public int Bad; public int Depth; public List<string> Messages = new List<string>();
            public string Summary { get { return "lines=" + Lines + " bad=" + Bad + " depth=" + Depth; } }
        }

        /// <summary>Validates a whole file text (CRLF, optional final CRLF) or a block.</summary>
        public static Validation Validate(string text)
        {
            var v = new Validation();
            var lines = text.Split(new[] { NL }, StringSplitOptions.None).ToList();
            if (lines.Count > 0 && lines[lines.Count - 1] == "") lines.RemoveAt(lines.Count - 1);
            v.Lines = lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                if (!VPatterns.Any(p => p.IsMatch(l)))
                {
                    v.Bad++;
                    if (v.Bad <= 10) v.Messages.Add("line " + (i + 1) + ": " + Cut(l, 120));
                }
                if (l.EndsWith("{", StringComparison.Ordinal)) v.Depth++;
                else if (IsClose(l)) v.Depth--;
                if (v.Depth < 0) { v.Messages.Add("negative depth at line " + (i + 1)); break; }
            }
            if (Regex.IsMatch(text, "(?<!\r)\n")) { v.Bad++; v.Messages.Add("line ending is not CRLF"); }
            v.Ok = v.Bad == 0 && v.Depth == 0;
            return v;
        }
    }
}

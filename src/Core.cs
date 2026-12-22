// Reading TRP3 SavedVariables, building minimal edits and saving them safely.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Trp3Editor
{
    public sealed class Block
    {
        public string Key; public int S = -1, E = -1;
        public string Orig;                  // text in the file; null = the block is not in the file yet
        public string Header;                // first line, e.g. ["misc"] = {  or  TRP3_Notes = {
        public bool Versioned = true;        // its "v" goes up by one when it changes
        public bool InPlayer = true;         // inside the profile's ["player"] table
        public LNode Node, OrigNode; public string Err = ""; public double OrigV;
        public string Ser(LNode n) { return Lua.SerWith(Header, n); }
        public bool Dirty
        {
            get
            {
                if (Node == null) return false;
                if (Orig == null) return Node.Items.Count > 0;
                return Ser(Node) != Orig;
            }
        }
    }

    public sealed class Profile
    {
        public string Id; public int S, E; public IList<string> SrcLines;
        public string Kind = "char";         // char = character profile, comp = companion profile, account = account-wide notes
        public Dictionary<string, Block> Blocks = new Dictionary<string, Block>();
        public bool IsNew, Deleted; public string Name = "", OrigName = "", SourceName = "";
        public int NameLine = -1; public string NameLineOrig;
        public LNode Links { get { return Node("links"); } }   // companion links: pet name or mount spell ID → type
        public bool Comp { get { return Kind == "comp"; } }

        public Block B(string key) { Block b; return Blocks.TryGetValue(key, out b) ? b : null; }
        public LNode Node(string key) { var b = B(key); return b == null ? null : b.Node; }
        public LNode Chars { get { return Node("characteristics"); } }
        public string CharStr(string k) { var n = Chars; return n == null ? null : n.GetStr(k); }
        public bool NameDirty { get { return NameLine >= 0 && Name != OrigName; } }
        public bool Dirty { get { return IsNew || Deleted || Blocks.Values.Any(b => b.Dirty) || NameDirty; } }
        public bool IsDefault { get { return Id.EndsWith("*", StringComparison.Ordinal); } }
        public string Label { get { return string.IsNullOrEmpty(Name) ? Id : Name; } }

        public string NameLineText()
        {
            return (NameLine >= 0 && Name == OrigName) ? NameLineOrig : "[\"profileName\"] = " + Lua.Encode(Name) + ",";
        }

        public void Reset()
        {
            foreach (var b in Blocks.Values) if (b.OrigNode != null) b.Node = b.OrigNode.Clone();
            Name = OrigName;
            Deleted = false;
        }
    }

    public sealed class Edit
    {
        public string Kind;  // block | newBlock | profileName | newProfile | deleteProfile
        public string PKind = "char";   // char | comp | account
        public string ProfileId, Key, Orig, Text, Header;
        public bool InPlayer;
        public Profile P;
    }

    public sealed class SavedFile
    {
        public string Path; public byte[] Bytes; public string Text; public long Mtime; public string ReadOnly = "";
        public List<string> Lines; public List<Profile> Profiles = new List<Profile>();
        public List<Profile> Companions = new List<Profile>();
        public bool HasCompanionList;   // TRP3_Companions.player exists (TRP3 creates it at the first login)
        public Profile AccountNotes;    // TRP3_Notes, or null if the file has none
        public IEnumerable<Profile> All
        {
            get
            {
                foreach (var p in Profiles) yield return p;
                foreach (var p in Companions) yield return p;
                if (AccountNotes != null) yield return AccountNotes;
            }
        }
        /// <summary>TRP3_Characters: which profile each character uses.</summary>
        public List<CharEntry> Characters = new List<CharEntry>();
        /// <summary>Profile ID → characters using it (current choices, unsaved ones included).</summary>
        public Dictionary<string, List<string>> Chars
        {
            get
            {
                var d = new Dictionary<string, List<string>>();
                foreach (var c in Characters)
                {
                    if (c.ProfileId == null) continue;
                    List<string> l;
                    if (!d.TryGetValue(c.ProfileId, out l)) d[c.ProfileId] = l = new List<string>();
                    l.Add(c.Key);
                }
                return d;
            }
        }
    }

    /// <summary>A character of TRP3_Characters ("Name-Realm") and the profile it uses.</summary>
    public sealed class CharEntry
    {
        public string Key;
        public string OrigProfileId, ProfileId;   // null = no profileID line (TRP3 then uses the default profile)
        public string OrigLine;                   // the ["profileID"] = "..." line as it is in the file
        public bool Dirty { get { return ProfileId != OrigProfileId; } }
    }

    public sealed class SaveResult
    {
        public bool Ok; public string Error = ""; public string Detail = ""; public string Backup = ""; public string Validation = "";
        public List<string> Messages = new List<string>(); public List<string> Applied = new List<string>();
    }

    public static class TrpFile
    {
        public static readonly string[] BlockKeys = { "characteristics", "character", "about", "misc" };
        static readonly UTF8Encoding Enc = new UTF8Encoding(false);
        static readonly UTF8Encoding EncStrict = new UTF8Encoding(false, true);
        static readonly Regex ReProfileHeader = new Regex("^\\[\"(.+)\"\\] = \\{$", RegexOptions.Compiled);
        public static readonly Regex ReNewId = new Regex("^[0-9]{4}[0-9A-Za-z]{11}$", RegexOptions.Compiled);
        static readonly Regex ReAnyId = new Regex("^[0-9A-Za-z*]{1,40}$", RegexOptions.Compiled);

        public static long MtimeOf(string path) { return File.GetLastWriteTimeUtc(path).Ticks; }

        public static SavedFile ReadRaw(string path)
        {
            var f = new SavedFile { Path = path };
            f.Bytes = File.ReadAllBytes(path);
            f.Mtime = MtimeOf(path);
            try { f.Text = EncStrict.GetString(f.Bytes); }
            catch (DecoderFallbackException) { f.ReadOnly = "the file is not valid UTF-8"; }
            if (f.Text != null)
            {
                if (f.Bytes.Length >= 3 && f.Bytes[0] == 0xEF && f.Bytes[1] == 0xBB && f.Bytes[2] == 0xBF) f.ReadOnly = "the file starts with a byte order mark (BOM)";
                else if (!Enc.GetBytes(f.Text).SequenceEqual(f.Bytes)) f.ReadOnly = "the UTF-8 conversion is not reversible";
            }
            return f;
        }

        public static SavedFile Load(string path)
        {
            var f = ReadRaw(path);
            if (f.Text == null) throw new LuaException("Cannot read the file: " + f.ReadOnly);
            if (Regex.IsMatch(f.Text, "(?<!\r)\n")) f.ReadOnly = "the file's lines do not end with CRLF";
            f.Lines = f.Text.Split(new[] { Lua.NL }, StringSplitOptions.None).ToList();
            var L = f.Lines;
            int ps0 = L.IndexOf("TRP3_Profiles = {");
            if (ps0 < 0) throw new LuaException("TRP3_Profiles not found: this does not look like a Total RP 3 file.");
            int pe0 = Lua.BlockEnd(L, ps0);
            for (int i = ps0 + 1; i < pe0; i++)
            {
                var m = ReProfileHeader.Match(L[i]);
                if (!m.Success) continue;
                int e = Lua.BlockEnd(L, i);
                f.Profiles.Add(ReadProfile(L, i, e, m.Groups[1].Value));
                i = e;
            }
            int cs = L.IndexOf("TRP3_Characters = {");
            if (cs >= 0)
            {
                int ce = Lua.BlockEnd(L, cs);
                for (int i = cs + 1; i < ce; i++)
                {
                    object key;
                    if (!Lua.TryParseKeyLine(L[i], out key)) continue;
                    if (!L[i].EndsWith("{", StringComparison.Ordinal)) continue;
                    int e = Lua.BlockEnd(L, i);
                    const string pfx = "[\"profileID\"] = ";
                    int pi = Lua.FindChild(L, i, e, null, pfx);
                    var chr = new CharEntry { Key = Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture) };
                    bool ok = key is string;
                    if (pi >= 0)
                    {
                        var raw = L[pi].Substring(pfx.Length, L[pi].Length - pfx.Length - 1);
                        if (raw.StartsWith("\"", StringComparison.Ordinal) && L[pi].EndsWith(",", StringComparison.Ordinal)) { chr.OrigProfileId = chr.ProfileId = Lua.Decode(raw); chr.OrigLine = L[pi]; }
                        else ok = false;   // not a plain string: left alone
                    }
                    if (ok) f.Characters.Add(chr);
                    i = e;
                }
            }
            // companion profiles: TRP3_Companions.player[profileID]
            int co = L.IndexOf("TRP3_Companions = {");
            if (co >= 0)
            {
                int coe = Lua.BlockEnd(L, co);
                int cp = Lua.FindChild(L, co, coe, "[\"player\"] = {", null);
                if (cp >= 0)
                {
                    f.HasCompanionList = true;
                    int cpe = Lua.BlockEnd(L, cp);
                    for (int i = cp + 1; i < cpe; i++)
                    {
                        var m = ReProfileHeader.Match(L[i]);
                        if (!m.Success) { if (L[i].EndsWith("{", StringComparison.Ordinal)) i = Lua.BlockEnd(L, i); continue; }
                        int e = Lua.BlockEnd(L, i);
                        f.Companions.Add(ReadProfile(L, i, e, m.Groups[1].Value, "comp"));
                        i = e;
                    }
                }
            }
            // account-wide notes: TRP3_Notes[profileID] = text
            int an = L.IndexOf(AccountNotesHeader);
            if (an >= 0)
            {
                int ane = Lua.BlockEnd(L, an);
                var ap = new Profile { Id = "TRP3_Notes", Kind = "account", S = an, E = ane, SrcLines = L, Name = "Account-wide notes", OrigName = "Account-wide notes" };
                ReadBlock(ap, L, an, "notes", AccountNotesHeader, false, false);
                f.AccountNotes = ap;
            }
            return f;
        }

        public const string AccountNotesHeader = "TRP3_Notes = {";
        public static readonly string[] CompKeys = { "data", "PE", "links" };

        /// <summary>Reads one block whose header is at line bi (or -1: the block is not in the file and starts empty).</summary>
        static void ReadBlock(Profile p, IList<string> lines, int bi, string key, string header, bool versioned, bool inPlayer)
        {
            var b = new Block { Key = key, Header = header, Versioned = versioned, InPlayer = inPlayer };
            p.Blocks[key] = b;
            if (bi < 0) { b.Node = LNode.Table(); b.OrigNode = LNode.Table(); return; }
            int be = Lua.BlockEnd(lines, bi);
            b.S = bi; b.E = be; b.Orig = string.Join(Lua.NL, lines.Skip(bi).Take(be - bi + 1));
            try
            {
                int end;
                var node = Lua.ParseTable(lines, bi, out end);
                if (b.Ser(node) != b.Orig) b.Err = "re-reading it does not give back the original text";
                else { b.Node = node; b.OrigNode = node.Clone(); b.OrigV = node.GetNum("v") ?? 0; }
            }
            catch (LuaException x) { b.Err = x.Message; }
        }

        static string Hdr(string key) { return "[\"" + key + "\"] = {"; }

        public static Profile ReadProfile(IList<string> lines, int s, int e, string id, string kind = "char")
        {
            var p = new Profile { Id = id, S = s, E = e, SrcLines = lines, Kind = kind };
            if (kind == "comp")
            {
                foreach (var key in new[] { "data", "PE" })
                {
                    int bi = Lua.FindChild(lines, s, e, Hdr(key), null);
                    if (bi >= 0) ReadBlock(p, lines, bi, key, Hdr(key), true, false);
                }
                // links: companion ID → MOUNT / BATTLE_PET / PET; no version number (TRP3 does not count it either)
                ReadBlock(p, lines, Lua.FindChild(lines, s, e, Hdr("links"), null), "links", Hdr("links"), false, false);
            }
            else
            {
                int pl = Lua.FindChild(lines, s, e, Hdr("player"), null);
                if (pl >= 0)
                {
                    int ple = Lua.BlockEnd(lines, pl);
                    foreach (var key in BlockKeys)
                    {
                        int bi = Lua.FindChild(lines, pl, ple, Hdr(key), null);
                        if (bi >= 0) ReadBlock(p, lines, bi, key, Hdr(key), true, true);
                    }
                }
                // private notes of this profile about other players (or itself): not versioned, created when first needed
                ReadBlock(p, lines, Lua.FindChild(lines, s, e, Hdr("notes"), null), "notes", Hdr("notes"), false, false);
            }
            int ni = Lua.FindChild(lines, s, e, null, "[\"profileName\"] = ");
            if (ni >= 0)
            {
                var m = Lua.ProfileNameLine.Match(lines[ni]);
                if (m.Success) { p.NameLine = ni; p.NameLineOrig = lines[ni]; p.Name = p.OrigName = Lua.Decode(m.Groups[1].Value); }
            }
            return p;
        }

        /// <summary>The lines of a profile as it is now, unsaved changes included (first line: its ["id"] = { header).</summary>
        public static List<string> CurrentLines(Profile src)
        {
            var lines = src.SrcLines.Skip(src.S).Take(src.E - src.S + 1).ToList();
            var p0 = ReadProfile(lines, 0, lines.Count - 1, src.Id, src.Kind);
            return ProfileText(src, lines, p0).Split(new[] { Lua.NL }, StringSplitOptions.None).ToList();
        }

        /// <summary>Copies a profile under a new ID, as an unsaved new profile.</summary>
        public static Profile CloneProfile(SavedFile f, Profile src, string newId, string newName)
        {
            // the source may have unsaved changes: copy its current state
            var nl = CurrentLines(src);
            nl[0] = "[\"" + newId + "\"] = {";
            if (src.Comp)
            {
                // a companion can be linked to one profile only: the copy starts with no links
                int li = Lua.FindChild(nl, 0, nl.Count - 1, Hdr("links"), null);
                if (li >= 0) { int le = Lua.BlockEnd(nl, li); nl.RemoveRange(li, le - li + 1); nl.InsertRange(li, new[] { Hdr("links"), "}," }); }
            }
            var p = ReadProfile(nl, 0, nl.Count - 1, newId, src.Kind);
            p.IsNew = true; p.SourceName = src.Label;
            if (p.NameLine >= 0) p.Name = newName;
            if (src.Comp && p.Node("data") != null && (p.Node("data").GetStr("NA") ?? "") == "") p.Node("data").SetStr("NA", newName);
            return p;
        }

        /// <summary>A new, empty companion profile (what Total RP 3 creates with "Create profile").</summary>
        public static Profile NewCompanion(string newId, string name, string icon)
        {
            var nl = new List<string> {
                "[\"" + newId + "\"] = {",
                "[\"profileName\"] = " + Lua.Encode(name) + ",",
                Hdr("data"), "[\"IC\"] = " + Lua.Encode(icon) + ",", "[\"NA\"] = " + Lua.Encode(name) + ",", "[\"v\"] = 1,", "},",
                Hdr("PE"), "[\"v\"] = 1,", "},",
                Hdr("links"), "},",
                "},",
            };
            var p = ReadProfile(nl, 0, nl.Count - 1, newId, "comp");
            p.IsNew = true; p.SourceName = "an empty profile";
            p.OrigName = "";
            return p;
        }

        // Full text of a profile with its current (edited) blocks.
        static string ProfileText(Profile current, List<string> lines, Profile positions)
        {
            var L = new List<string>(lines);
            var reps = new List<Tuple<int, int, List<string>>>();
            foreach (var k in current.Blocks.Keys)
            {
                var pos = positions.B(k); var cur = current.B(k);
                if (pos == null || cur == null || cur.Node == null) continue;
                if (pos.S >= 0) reps.Add(Tuple.Create(pos.S, pos.E, cur.Ser(cur.Node)
                    .Split(new[] { Lua.NL }, StringSplitOptions.None).ToList()));
                else if (cur.Node.Items.Count > 0 && !cur.InPlayer)   // block not in the file yet: added before the closing line
                    reps.Add(Tuple.Create(L.Count - 1, L.Count - 2, cur.Ser(cur.Node).Split(new[] { Lua.NL }, StringSplitOptions.None).ToList()));
            }
            if (positions.NameLine >= 0) reps.Add(Tuple.Create(positions.NameLine, positions.NameLine, new List<string> { current.NameLineText() }));
            foreach (var r in reps.OrderByDescending(r => r.Item1))
            {
                L.RemoveRange(r.Item1, r.Item2 - r.Item1 + 1);
                L.InsertRange(r.Item1, r.Item3);
            }
            return string.Join(Lua.NL, L);
        }

        static LNode Bumped(Block b)
        {
            var c = b.Node.Clone();
            c.SetNum("v", b.OrigV + 1);
            return c;
        }

        public static List<Edit> BuildEdits(IEnumerable<Profile> profiles)
        {
            var edits = new List<Edit>();
            foreach (var p in profiles)
            {
                if (p.IsNew && p.Kind != "account")
                {
                    var lines = p.SrcLines.Skip(p.S).Take(p.E - p.S + 1).ToList();
                    edits.Add(new Edit { Kind = "newProfile", PKind = p.Kind, ProfileId = p.Id, Orig = "", Text = ProfileText(p, lines, p), P = p });
                    continue;
                }
                if (p.Deleted)
                {
                    // the whole profile entry goes; any other change to it is irrelevant
                    if (!p.IsDefault && p.Kind != "account") edits.Add(new Edit { Kind = "deleteProfile", PKind = p.Kind, ProfileId = p.Id, Orig = string.Join(Lua.NL, p.SrcLines.Skip(p.S).Take(p.E - p.S + 1)), Text = "", P = p });
                    continue;
                }
                foreach (var b in p.Blocks.Values)
                {
                    if (!b.Dirty) continue;
                    if (b.Orig == null)
                        edits.Add(new Edit { Kind = "newBlock", PKind = p.Kind, ProfileId = p.Id, Key = b.Key, Header = b.Header, InPlayer = b.InPlayer, Orig = "", Text = b.Ser(b.Node), P = p });
                    else
                        edits.Add(new Edit { Kind = "block", PKind = p.Kind, ProfileId = p.Id, Key = b.Key, Header = b.Header, InPlayer = b.InPlayer, Orig = b.Orig, Text = b.Ser(b.Versioned ? Bumped(b) : b.Node), P = p });
                }
                if (p.NameDirty) edits.Add(new Edit { Kind = "profileName", PKind = p.Kind, ProfileId = p.Id, Key = "profileName", Orig = p.NameLineOrig, Text = p.NameLineText(), P = p });
            }
            return edits;
        }

        /// <summary>Edits for the characters whose profile was changed. They go last: their profile must exist by then.</summary>
        public static List<Edit> CharEdits(SavedFile f)
        {
            var o = new List<Edit>();
            foreach (var c in f.Characters.Where(x => x.Dirty && x.ProfileId != null))
                o.Add(new Edit { Kind = "charProfile", PKind = "character", Key = c.Key, ProfileId = c.ProfileId, Orig = c.OrigLine, Text = "[\"profileID\"] = " + Lua.Encode(c.ProfileId) + "," });
            return o;
        }

        // ------------------------------------------------------------------ applying edits to the text on disk
        sealed class Bad : Exception { public readonly string Code; public Bad(string code, string m) : base(m) { Code = code; } }

        static List<string> AssertBlock(string text, string header, string what, string close = "},")
        {
            var nl = text.Split(new[] { Lua.NL }, StringSplitOptions.None).ToList();
            if (nl[0] != header) throw new Bad("bad", what + ": unexpected header");
            if (nl[nl.Count - 1] != close) throw new Bad("bad", what + ": unexpected closing line");
            if (Lua.BlockEnd(nl, 0) != nl.Count - 1) throw new Bad("bad", what + ": unbalanced block");
            return nl;
        }

        /// <summary>The only blocks the editor may write: kind of profile, block, inside ["player"] or not.</summary>
        static bool Allowed(string pkind, string key, bool inPlayer)
        {
            if (pkind == "char") return inPlayer ? BlockKeys.Contains(key) : key == "notes";
            if (pkind == "comp") return !inPlayer && CompKeys.Contains(key);
            return false;
        }

        /// <summary>The table that holds the profiles of this kind: TRP3_Profiles or TRP3_Companions.player.</summary>
        static void Container(List<string> L, string pkind, out int s, out int e)
        {
            if (pkind == "comp")
            {
                int co = L.IndexOf("TRP3_Companions = {");
                if (co < 0) throw new Bad("conflict", "TRP3_Companions not found");
                s = Lua.FindChild(L, co, Lua.BlockEnd(L, co), Hdr("player"), null);
                if (s < 0) throw new Bad("conflict", "TRP3_Companions has no player list: log in once with Total RP 3");
                e = Lua.BlockEnd(L, s);
                return;
            }
            if (pkind != "char") throw new Bad("bad", "unknown profile kind: " + pkind);
            s = L.IndexOf("TRP3_Profiles = {");
            if (s < 0) throw new Bad("bad", "TRP3_Profiles not found");
            e = Lua.BlockEnd(L, s);
        }

        public static string ApplyEdits(string text, IList<Edit> edits, List<string> applied)
        {
            var L = text.Split(new[] { Lua.NL }, StringSplitOptions.None).ToList();
            foreach (var ed in edits)
            {
                if (ed.PKind == "account")
                {
                    // the whole TRP3_Notes table, replaced only if it is still identical on disk
                    if (ed.Kind != "block" || ed.Key != "notes" || ed.Header != AccountNotesHeader) throw new Bad("bad", "edit not allowed on the account notes");
                    int ai = L.IndexOf(AccountNotesHeader);
                    if (ai < 0) throw new Bad("conflict", "TRP3_Notes not found");
                    int ae = Lua.BlockEnd(L, ai);
                    if (string.Join(Lua.NL, L.GetRange(ai, ae - ai + 1)) != ed.Orig) throw new Bad("conflict", "the account-wide notes changed on disk");
                    var anl = AssertBlock(ed.Text, AccountNotesHeader, "account notes", "}");
                    L.RemoveRange(ai, ae - ai + 1);
                    L.InsertRange(ai, anl);
                    applied.Add("account notes");
                    continue;
                }
                if (ed.Kind == "charProfile")
                {
                    // TRP3_Characters["Name-Realm"].profileID: the profile the character uses at its next login
                    var pid = ed.ProfileId ?? "";
                    if (ed.PKind != "character" || !ReAnyId.IsMatch(pid) || ed.Text != "[\"profileID\"] = " + Lua.Encode(pid) + "," || string.IsNullOrEmpty(ed.Key)) throw new Bad("bad", "invalid character edit");
                    int cps, cpe; Container(L, "char", out cps, out cpe);
                    if (Lua.FindChild(L, cps, cpe, "[\"" + pid + "\"] = {", null) < 0) throw new Bad("conflict", "profile " + pid + " not found for " + ed.Key);
                    int cs = L.IndexOf("TRP3_Characters = {");
                    if (cs < 0) throw new Bad("conflict", "TRP3_Characters not found");
                    int cse = Lua.BlockEnd(L, cs);
                    int ci = Lua.FindChild(L, cs, cse, Lua.MakeKey(ed.Key) + " = {", null);
                    if (ci < 0) throw new Bad("conflict", "character " + ed.Key + " not found");
                    int cie = Lua.BlockEnd(L, ci);
                    int li = Lua.FindChild(L, ci, cie, null, "[\"profileID\"] = ");
                    if (ed.Orig == null)
                    {
                        if (li >= 0) throw new Bad("conflict", "the profile of " + ed.Key + " changed on disk");
                        L.Insert(ci + 1, ed.Text);
                    }
                    else
                    {
                        if (li < 0 || L[li] != ed.Orig) throw new Bad("conflict", "the profile of " + ed.Key + " changed on disk");
                        L[li] = ed.Text;
                    }
                    applied.Add("character " + ed.Key + " → " + pid);
                    continue;
                }
                int ps0, pe0;
                Container(L, ed.PKind ?? "char", out ps0, out pe0);
                if (ed.Header == null && ed.Key != null && (ed.Kind == "block" || ed.Kind == "newBlock"))
                {
                    // edits built by hand (tests): the usual place of a character block
                    ed.Header = Hdr(ed.Key); ed.InPlayer = BlockKeys.Contains(ed.Key);
                }
                var id = ed.ProfileId ?? "";
                if (!ReAnyId.IsMatch(id)) throw new Bad("bad", "invalid profile ID: " + id);
                var pHeader = "[\"" + id + "\"] = {";
                int pi = Lua.FindChild(L, ps0, pe0, pHeader, null);
                switch (ed.Kind)
                {
                    case "newProfile":
                        {
                            if (!ReNewId.IsMatch(id)) throw new Bad("bad", "invalid new profile ID: " + id);
                            if (pi >= 0) throw new Bad("conflict", "profile " + id + " already exists");
                            var nl = AssertBlock(ed.Text, pHeader, "new profile " + id);
                            L.InsertRange(pe0, nl);
                            applied.Add("new profile " + id);
                            break;
                        }
                    case "deleteProfile":
                        {
                            if (id.EndsWith("*", StringComparison.Ordinal)) throw new Bad("bad", "the default profile cannot be deleted");
                            if (pi < 0) throw new Bad("conflict", "profile " + id + " not found");
                            int pe = Lua.BlockEnd(L, pi);
                            if (string.Join(Lua.NL, L.GetRange(pi, pe - pi + 1)) != ed.Orig) throw new Bad("conflict", "profile " + id + " changed on disk");
                            L.RemoveRange(pi, pe - pi + 1);
                            applied.Add("deleted profile " + id);
                            break;
                        }
                    case "profileName":
                        {
                            if (pi < 0) throw new Bad("conflict", "profile " + id + " not found");
                            int pe = Lua.BlockEnd(L, pi);
                            int ni = Lua.FindChild(L, pi, pe, null, "[\"profileName\"] = ");
                            if (ni < 0) throw new Bad("conflict", "profileName not found in " + id);
                            if (L[ni] != ed.Orig) throw new Bad("conflict", "the name of profile " + id + " changed on disk");
                            if (!Lua.ProfileNameLine.IsMatch(ed.Text)) throw new Bad("bad", "invalid profileName line");
                            L[ni] = ed.Text;
                            applied.Add(id + " profileName");
                            break;
                        }
                    case "newBlock":
                        {
                            // a block that was not in the profile (e.g. its first note): added before the profile's closing line
                            if (!Allowed(ed.PKind, ed.Key, ed.InPlayer) || ed.InPlayer || ed.Header != Hdr(ed.Key)) throw new Bad("bad", "block not allowed: " + ed.Key);
                            if (pi < 0) throw new Bad("conflict", "profile " + id + " not found");
                            int pe = Lua.BlockEnd(L, pi);
                            if (Lua.FindChild(L, pi, pe, ed.Header, null) >= 0) throw new Bad("conflict", "block " + ed.Key + " of profile " + id + " was added on disk");
                            var nl = AssertBlock(ed.Text, ed.Header, id + " " + ed.Key);
                            L.InsertRange(pe, nl);
                            applied.Add(id + " " + ed.Key + " (new)");
                            break;
                        }
                    case "block":
                        {
                            if (!Allowed(ed.PKind, ed.Key, ed.InPlayer) || ed.Header != Hdr(ed.Key)) throw new Bad("bad", "block not allowed: " + ed.Key);
                            if (pi < 0) throw new Bad("conflict", "profile " + id + " not found");
                            int pe = Lua.BlockEnd(L, pi);
                            int pl = pi, ple = pe;
                            if (ed.InPlayer)
                            {
                                pl = Lua.FindChild(L, pi, pe, "[\"player\"] = {", null);
                                if (pl < 0) throw new Bad("conflict", "player not found in " + id);
                                ple = Lua.BlockEnd(L, pl);
                            }
                            var hdr = ed.Header;
                            int bi = Lua.FindChild(L, pl, ple, hdr, null);
                            if (bi < 0) throw new Bad("conflict", "block " + ed.Key + " not found in " + id);
                            int be = Lua.BlockEnd(L, bi);
                            var old = string.Join(Lua.NL, L.GetRange(bi, be - bi + 1));
                            if (old != ed.Orig) throw new Bad("conflict", "block " + ed.Key + " of profile " + id + " changed on disk");
                            var nl = AssertBlock(ed.Text, hdr, id + " " + ed.Key);
                            L.RemoveRange(bi, be - bi + 1);
                            L.InsertRange(bi, nl);
                            applied.Add(id + " " + ed.Key);
                            break;
                        }
                    default: throw new Bad("bad", "unknown edit type: " + ed.Kind);
                }
            }
            return string.Join(Lua.NL, L);
        }

        /// <summary>
        /// Saves the edits: WoW check, re-read and mtime check, apply, validate, backup, write, verify.
        /// Error codes: wow_running, changed, conflict, invalid, bad, io.
        /// </summary>
        public static SaveResult Save(string path, long baseMtime, IList<Edit> edits, bool force, Func<bool> wowOpen)
        {
            var r = new SaveResult();
            try
            {
                if (edits.Count == 0) throw new Bad("bad", "nothing to save");
                if (wowOpen()) { r.Error = "wow_running"; return r; }
                var cur = ReadRaw(path);
                if (cur.ReadOnly != "") throw new Bad("bad", "read-only file: " + cur.ReadOnly);
                if (cur.Mtime != baseMtime && !force) { r.Error = "changed"; return r; }
                foreach (var ed in edits)
                {
                    if (ed.Kind == "deleteProfile") continue;
                    var v0 = Lua.Validate(ed.Text);
                    if (!v0.Ok) { r.Error = "invalid"; r.Detail = (ed.P != null ? ed.P.Label : ed.ProfileId) + " / " + (ed.Key ?? ed.Kind) + ": " + v0.Summary; r.Messages = v0.Messages; return r; }
                }
                var newText = ApplyEdits(cur.Text, edits, r.Applied);
                var v = Lua.Validate(newText);
                if (!v.Ok) { r.Error = "invalid"; r.Detail = v.Summary; r.Messages = v.Messages; return r; }
                if (newText == cur.Text) throw new Bad("bad", "the result is identical to the file: nothing to write");

                if (wowOpen()) { r.Error = "wow_running"; return r; }
                var bak = path + ".editor-" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + ".bak";
                for (int n = 2; File.Exists(bak); n++) bak = path + ".editor-" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "-" + n + ".bak";
                var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var newBytes = Enc.GetBytes(newText);
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    try { stream.Write(newBytes); stream.Flush(true); }
                    catch { stream.Dispose(); File.Delete(tmp); throw; }
                }
                try
                {
                    if (!File.ReadAllBytes(tmp).SequenceEqual(newBytes))
                        throw new Bad("io", "temporary file verification failed");
                    if (wowOpen()) { r.Error = "wow_running"; return r; }
                    if (!File.ReadAllBytes(path).SequenceEqual(cur.Bytes))
                    { r.Error = "changed"; return r; }
                    File.Replace(tmp, path, bak);
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
                r.Validation = v.Summary;
                r.Backup = System.IO.Path.GetFileName(bak);
                r.Ok = true;
                return r;
            }
            catch (Bad b) { r.Error = b.Code; r.Detail = b.Message; return r; }
            catch (LuaException x) { r.Error = "bad"; r.Detail = x.Message; return r; }
            catch (IOException x) { r.Error = "io"; r.Detail = x.Message; return r; }
            catch (UnauthorizedAccessException x) { r.Error = "io"; r.Detail = x.Message; return r; }
        }

        public static string NewId(IEnumerable<Profile> existing)
        {
            const string al = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
            var ids = new HashSet<string>(existing.Select(p => p.Id));
            while (true)
            {
                var id = DateTime.Now.ToString("MMddHHmmss");
                var b = new byte[5]; System.Security.Cryptography.RandomNumberGenerator.Fill(b);
                foreach (var x in b) id += al[x % al.Length];
                if (ReNewId.IsMatch(id) && !ids.Contains(id)) return id;
            }
        }
    }

    // ====================================================================== WoW installations
    public sealed class Install
    {
        public string Root, Flavor, FlavorDir, Account, SvFile, IconFile;
        public string FlavorName
        {
            get
            {
                var t = Flavor.Trim('_').Replace('_', ' ');
                return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t);
            }
        }
        public string Key { get { return Flavor + "|" + Account; } }
        public override string ToString() { return FlavorName + "  ·  " + Account; }
    }

    /// <summary>Paths that do not depend on upper or lower case: WoW under Wine on Linux runs on a case-sensitive file system.</summary>
    public static class Fs
    {
        /// <summary>The child folder (or file) of dir with this name, in any case, or null.</summary>
        public static string Child(string dir, string name, bool isDir)
        {
            if (string.IsNullOrEmpty(dir)) return null;
            var p = Path.Combine(dir, name);
            if (isDir ? Directory.Exists(p) : File.Exists(p)) return p;
            try
            {
                foreach (var e in isDir ? Directory.EnumerateDirectories(dir) : Directory.EnumerateFiles(dir))
                    if (string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase)) return e;
            }
            catch { }
            return null;
        }

        /// <summary>dir/parts[0]/parts[1]/…, in any case; the last part is a file when lastIsFile. Null if missing.</summary>
        public static string Find(string dir, bool lastIsFile, params string[] parts)
        {
            var cur = dir;
            for (int i = 0; i < parts.Length && cur != null; i++) cur = Child(cur, parts[i], !(lastIsFile && i == parts.Length - 1));
            return cur;
        }
    }

    public static class Wow
    {
        static readonly Regex ReFlavor = new Regex("^_[a-z0-9_]+_$", RegexOptions.IgnoreCase);

        /// <summary>Returns the WoW root for a folder the user picked (root, a flavor folder, or a WTF folder).</summary>
        public static string NormalizeRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return dir;
            var d = new DirectoryInfo(dir);
            for (var x = d; x != null; x = x.Parent)
            {
                if (ReFlavor.IsMatch(x.Name) && x.Parent != null) return x.Parent.FullName;
            }
            return d.FullName;
        }

        /// <summary>The usual places of a WoW installation on this system, most likely first.</summary>
        public static List<string> Candidates()
        {
            var l = new List<string>();
            if (OperatingSystem.IsWindows())
            {
                try
                {
                    foreach (var k in new[] { @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft", @"SOFTWARE\Blizzard Entertainment\World of Warcraft" })
                    {
                        using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(k))
                        {
                            var p = key == null ? null : key.GetValue("InstallPath") as string;
                            if (!string.IsNullOrEmpty(p)) l.Add(p.TrimEnd('\\'));
                        }
                    }
                }
                catch { }
                l.AddRange(new[] { @"C:\Program Files (x86)\World of Warcraft", @"C:\Program Files\World of Warcraft", @"D:\World of Warcraft", @"D:\Games\World of Warcraft" });
                return l;
            }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS())
            {
                l.Add("/Applications/World of Warcraft");
                l.Add(Path.Combine(home, "Applications", "World of Warcraft"));
                return l;
            }
            // Linux: WoW runs in a Wine prefix (Lutris, Bottles, Steam/Proton, plain Wine)
            var prefixes = new List<string> {
                Path.Combine(home, "Games", "battlenet"), Path.Combine(home, "Games", "battle-net"), Path.Combine(home, "Games", "world-of-warcraft"),
                Path.Combine(home, "Games", "World of Warcraft"), Path.Combine(home, ".wine"),
            };
            foreach (var bottles in new[] {
                Path.Combine(home, ".local", "share", "bottles", "bottles"),
                Path.Combine(home, ".var", "app", "com.usebottles.bottles", "data", "bottles", "bottles"),
                Path.Combine(home, ".steam", "steam", "steamapps", "compatdata"),
                Path.Combine(home, ".local", "share", "Steam", "steamapps", "compatdata") })
            {
                try
                {
                    if (!Directory.Exists(bottles)) continue;
                    foreach (var d in Directory.GetDirectories(bottles)) { prefixes.Add(d); prefixes.Add(Path.Combine(d, "pfx")); }
                }
                catch { }
            }
            foreach (var px in prefixes)
            {
                l.Add(Path.Combine(px, "drive_c", "Program Files (x86)", "World of Warcraft"));
                l.Add(Path.Combine(px, "drive_c", "Program Files", "World of Warcraft"));
            }
            return l;
        }

        public static string GuessRoot()
        {
            foreach (var p in Candidates())
            {
                try { if (Directory.Exists(p) && Discover(NormalizeRoot(p)).Count > 0) return NormalizeRoot(p); } catch { }
            }
            foreach (var p in Candidates()) if (Directory.Exists(p)) return NormalizeRoot(p);
            return null;
        }

        public static List<Install> Discover(string root)
        {
            var list = new List<Install>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            foreach (var fd in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var flavor = Path.GetFileName(fd);
                if (!ReFlavor.IsMatch(flavor)) continue;
                var acc = Fs.Find(fd, false, "WTF", "Account");
                if (acc == null) continue;
                foreach (var ad in Directory.GetDirectories(acc).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var an = Path.GetFileName(ad);
                    if (an.Equals("SavedVariables", StringComparison.OrdinalIgnoreCase)) continue;
                    var sv = Fs.Find(ad, true, "SavedVariables", "totalRP3.lua");
                    if (sv == null) continue;
                    list.Add(new Install { Root = root, Flavor = flavor, FlavorDir = fd, Account = an, SvFile = sv, IconFile = FindIconFile(root, flavor) });
                }
            }
            return list;
        }

        // LibRPMedia ships one icon list per game type; pick the one for this flavor.
        public static string IconSetFor(string flavor)
        {
            var f = flavor.ToLowerInvariant();
            if (f.Contains("forever")) return "Forever";
            if (f.Contains("classic_era") || f.Contains("vanilla") || f.Contains("hardcore")) return "Vanilla";
            if (f.Contains("anniversary") || f.Contains("tbc")) return "TBC";
            if (f.Contains("classic")) return "Mists";
            return "Standard";
        }

        public static readonly string[] AddonDir = { "Interface", "AddOns", "totalRP3" };

        public static string FindIconFile(string root, string flavor)
        {
            var parts = AddonDir.Concat(new[] { "Libs", "LibRPMedia", "LibRPMediaData_" + IconSetFor(flavor) + ".lua" }).ToArray();
            var own = Fs.Find(Path.Combine(root, flavor), true, parts);
            if (own != null) return own;
            try
            {
                foreach (var fd in Directory.GetDirectories(root))
                {
                    var p = Fs.Find(fd, true, parts);
                    if (p != null) return p;
                }
            }
            catch { }
            return null;
        }

        // ------------------------------------------------------------------ running game check
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static string WindowsProcessPath(Process p)
        {
            IntPtr h = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, p.Id);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>Where a process runs from, as far as it can be read: its path, or on Linux its command line (a Windows path under Wine).</summary>
        static string UnixProcessWhere(Process p)
        {
            if (OperatingSystem.IsLinux())
            {
                try
                {
                    var cmd = File.ReadAllText("/proc/" + p.Id + "/cmdline").Replace('\0', ' ').Trim();
                    if (cmd != "") return cmd;
                }
                catch { }
                try { var t = new FileInfo("/proc/" + p.Id + "/exe").LinkTarget; if (!string.IsNullOrEmpty(t)) return t; } catch { }
                return null;
            }
            try { return p.MainModule?.FileName; } catch { return null; }
        }

        static bool WowLike(string name)
        {
            if (name.StartsWith("wowthing", StringComparison.OrdinalIgnoreCase)) return false;
            if (name.StartsWith("wow", StringComparison.OrdinalIgnoreCase))
                return OperatingSystem.IsWindows() || !name.StartsWith("wowup", StringComparison.OrdinalIgnoreCase);
            return !OperatingSystem.IsWindows() && name.StartsWith("World of Warcraft", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True if a WoW client from this flavor folder is running. A WoW-like process whose path
        /// cannot be read counts as running (safer: no writing).
        /// </summary>
        public static bool IsRunning(string flavorDir)
        {
            var full = Path.GetFullPath(flavorDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var flavor = Path.GetFileName(full);
            // Wine: the game's path is a Windows path such as C:\Program Files (x86)\World of Warcraft\_retail_\Wow.exe
            var inFlavor = new Regex("(^|[\\\\/])" + Regex.Escape(flavor) + "[\\\\/]", RegexOptions.IgnoreCase);
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (!WowLike(p.ProcessName)) continue;
                    if (OperatingSystem.IsWindows())
                    {
                        var path = WindowsProcessPath(p);
                        if (path == null) return true;
                        if (path.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) return true;
                        continue;
                    }
                    var where = UnixProcessWhere(p);
                    if (where == null) return true;
                    if (where.StartsWith(full + "/", StringComparison.Ordinal) || inFlavor.IsMatch(where)) return true;
                }
                catch { }
                finally { p.Dispose(); }
            }
            return false;
        }
    }

    // ====================================================================== icon list (LibRPMedia)
    public sealed class IconList
    {
        public string Source; public string[] Names; public long[] Ids;
        HashSet<string> nameSet; Dictionary<long, string> idToName;

        public static IconList Load(string file)
        {
            string idLine = null, nameLine = null;
            foreach (var l in File.ReadLines(file))
            {
                if (l.StartsWith("db_icons_id = {", StringComparison.Ordinal)) idLine = l;
                else if (l.StartsWith("db_icons_name = {", StringComparison.Ordinal)) nameLine = l;
                if (idLine != null && nameLine != null) break;
            }
            if (idLine == null || nameLine == null) throw new LuaException("icon arrays not found in " + file);
            Func<string, string[]> inner = s =>
            {
                int a = s.IndexOf('{'), b = s.LastIndexOf('}');
                return s.Substring(a + 1, b - a - 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").ToArray();
            };
            var ids = inner(idLine).Select(x => long.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var names = inner(nameLine).Select(x => x.Trim('"')).ToArray();
            if (ids.Length != names.Length) throw new LuaException("invalid icon list in " + file);
            var il = new IconList { Source = file, Names = names, Ids = ids };
            il.nameSet = new HashSet<string>(names.Select(x => x.ToLowerInvariant()));
            il.idToName = new Dictionary<long, string>();
            for (int i = 0; i < ids.Length; i++) il.idToName[ids[i]] = names[i];
            return il;
        }

        /// <summary>The numeric file ID of an icon name (as Total RP 3 saves icons), or null.</summary>
        public string IdOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            int i = Array.FindIndex(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            return i < 0 || Ids[i] > 0x03ffffff ? null : Ids[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public bool Exists(string x)
        {
            if (string.IsNullOrEmpty(x)) return false;
            long id;
            if (Regex.IsMatch(x, "^\\d+$") && long.TryParse(x, out id)) return idToName.ContainsKey(id);
            return nameSet.Contains(x.ToLowerInvariant());
        }

        /// <summary>Icon name for a name or a numeric file ID ("" if unknown).</summary>
        public string NameOf(string x)
        {
            if (string.IsNullOrEmpty(x)) return "";
            long id;
            if (Regex.IsMatch(x, "^\\d+$") && long.TryParse(x, out id)) { string n; return idToName.TryGetValue(id, out n) ? n : ""; }
            return x;
        }
    }
}

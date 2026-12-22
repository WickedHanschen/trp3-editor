// Console self-test of the core logic. Works only on copies.
// Usage: SelfTest.exe <copy of totalRP3.lua> <work dir> [unused] [icon list .lua] [flavor]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Trp3Editor
{
    public static class SelfTest
    {
        static int fails;
        static void Ok(bool cond, string what) { Console.WriteLine((cond ? "  ok   " : "  FAIL ") + what); if (!cond) fails++; }

        public static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            var src = a[0]; var work = a[1];
            var rulesPath = a.Length > 2 ? a[2] : null; var iconPath = a.Length > 3 ? a[3] : null; var flavor = a.Length > 4 ? a[4] : "_retail_";
            Directory.CreateDirectory(work);
            var f = Path.Combine(work, "totalRP3.lua");
            if (Directory.EnumerateFileSystemEntries(work).Any())
            {
                Console.Error.WriteLine("SelfTest requires an empty work directory.");
                return 2;
            }
            File.Copy(src, f);
            var origBytes = File.ReadAllBytes(f);

            Console.WriteLine("== 1. lettura e rilettura identica");
            var sf = TrpFile.Load(f);
            int blocks = 0, bad = 0;
            foreach (var p in sf.Profiles) foreach (var b in p.Blocks.Values) { if (b.Orig == null) continue; blocks++; if (b.Err != "" || b.Ser(b.Node) != b.Orig) { bad++; Console.WriteLine("    " + p.Label + "/" + b.Key + ": " + b.Err); } }
            Ok(bad == 0, sf.Profiles.Count + " profili, " + blocks + " blocchi, " + bad + " diversi");
            Ok(sf.ReadOnly == "", "file scrivibile (" + (sf.ReadOnly == "" ? "UTF-8 senza BOM, CRLF" : sf.ReadOnly) + ")");
            Ok(TrpFile.BuildEdits(sf.Profiles).Count == 0, "nessuna modifica senza cambiamenti");
            Ok(Lua.Validate(sf.Text).Ok, "il file originale passa la validazione: " + Lua.Validate(sf.Text).Summary);

            Console.WriteLine("== 2. modifica di CU con testo difficile");
            var target = sf.Profiles.First(p => p.Node("character") != null && p.B("character").Err == "" && !p.IsDefault);
            var tricky = "Line \"quoted\" \\ back\\slash, literal \\n, accents àèìòù ≠ ’ — new\nline";
            var ch = target.Node("character");
            var oldCu = ch.GetStr("CU");
            ch.SetStr("CU", tricky);
            var edits = TrpFile.BuildEdits(sf.Profiles);
            Ok(edits.Count == 1 && edits[0].Key == "character", "una sola modifica (character di " + target.Label + ")");
            var r = TrpFile.Save(f, sf.Mtime, edits, false, () => false);
            Ok(r.Ok, "salvato: " + (r.Ok ? r.Validation : r.Error + " " + r.Detail));
            var bak = Path.Combine(work, r.Backup ?? "");
            Ok(r.Ok && File.Exists(bak) && File.ReadAllBytes(bak).SequenceEqual(origBytes), "backup identico all'originale: " + r.Backup);
            var sf2 = TrpFile.Load(f);
            var t2 = sf2.Profiles.First(p => p.Id == target.Id);
            Ok(t2.Node("character").GetStr("CU") == tricky, "CU riletto identico");
            Ok(t2.B("character").OrigV == target.B("character").OrigV + 1, "v del blocco: " + target.B("character").OrigV + " → " + t2.B("character").OrigV);
            int same = 0, diff = 0;
            foreach (var p in sf.Profiles)
            {
                var q = sf2.Profiles.First(x => x.Id == p.Id);
                foreach (var k in p.Blocks.Keys) { if (p == target && k == "character") continue; if (p.B(k).Orig == q.B(k).Orig) same++; else diff++; }
            }
            Ok(diff == 0, "tutti gli altri blocchi identici (" + same + ")");
            var tb = target.B("character");
            var before = string.Join(Lua.NL, sf.Lines.Take(tb.S)); var after = string.Join(Lua.NL, sf.Lines.Skip(tb.E + 1));
            var tb2 = t2.B("character");
            Ok(string.Join(Lua.NL, sf2.Lines.Take(tb2.S)) == before && string.Join(Lua.NL, sf2.Lines.Skip(tb2.E + 1)) == after, "testo prima e dopo il blocco identico byte per byte");
            var nb = File.ReadAllBytes(f);
            Ok(!(nb.Length >= 3 && nb[0] == 0xEF && nb[1] == 0xBB), "nessun BOM");
            Ok(sf2.ReadOnly == "", "CRLF e UTF-8 conservati");

            Console.WriteLine("== 3. protezioni");
            var p3 = sf2.Profiles.First(p => p.Id == target.Id);
            p3.Node("character").SetStr("CU", "test 3");
            var e3 = TrpFile.BuildEdits(sf2.Profiles);
            var r3 = TrpFile.Save(f, sf2.Mtime, e3, false, () => true);
            Ok(!r3.Ok && r3.Error == "wow_running", "WoW aperto → rifiutato (" + r3.Error + ")");
            var race = Path.Combine(work, "race.lua");
            File.Copy(f, race);
            int calls = 0;
            var raceResult = TrpFile.Save(race, sf2.Mtime, e3, true, () =>
            {
                if (++calls == 2) File.AppendAllText(race, Lua.NL);
                return false;
            });
            Ok(!raceResult.Ok && raceResult.Error == "changed" &&
                File.ReadAllText(race) == sf2.Text + Lua.NL, "preserve a concurrent edit");
            Ok(!Directory.EnumerateFiles(work, "*.tmp").Any(), "temporary file removed");
            var r4 = TrpFile.Save(f, sf2.Mtime - 1, e3, false, () => false);
            Ok(!r4.Ok && r4.Error == "changed", "file cambiato su disco → richiesta di conferma (" + r4.Error + ")");
            var e5 = new List<Edit> { new Edit { Kind = "block", ProfileId = target.Id, Key = "character", Orig = e3[0].Orig + "x", Text = e3[0].Text, P = p3 } };
            var r5 = TrpFile.Save(f, sf2.Mtime, e5, true, () => false);
            Ok(!r5.Ok && r5.Error == "conflict", "blocco cambiato su disco → rifiutato (" + r5.Error + ")");
            var e6 = new List<Edit> { new Edit { Kind = "block", ProfileId = target.Id, Key = "character", Orig = e3[0].Orig, Text = e3[0].Text.Replace("[\"CU\"] = ", "[\"CU\"] = broken "), P = p3 } };
            var r6 = TrpFile.Save(f, sf2.Mtime, e6, false, () => false);
            Ok(!r6.Ok && r6.Error == "invalid", "testo non valido → rifiutato (" + r6.Error + ")");
            var e7 = new List<Edit> { new Edit { Kind = "block", ProfileId = target.Id, Key = "inventory", Orig = "", Text = "", P = p3 } };
            var r7 = TrpFile.Save(f, sf2.Mtime, e7, false, () => false);
            Ok(!r7.Ok && r7.Error == "bad", "blocco non ammesso → rifiutato (" + r7.Error + ")");
            Ok(File.ReadAllBytes(f).SequenceEqual(nb), "il file non è stato toccato dai tentativi rifiutati");
            Ok(Directory.GetFiles(work, "*.bak").Length == 1, "nessun backup in più dai tentativi rifiutati");

            Console.WriteLine("== 4. nuovo profilo (copia)");
            var sf4 = TrpFile.Load(f);
            var srcP = sf4.Profiles.First(p => !p.IsDefault && p.Blocks.Values.All(b => b.Err == ""));
            srcP.Node("characteristics").SetStr("FN", srcP.CharStr("FN") + "X");  // unsaved change in the source is copied
            var id = TrpFile.NewId(sf4.Profiles);
            var np = TrpFile.CloneProfile(sf4, srcP, id, "Test Copy");
            srcP.Reset();
            sf4.Profiles.Add(np);
            var e8 = TrpFile.BuildEdits(sf4.Profiles);
            Ok(e8.Count == 1 && e8[0].Kind == "newProfile", "una modifica newProfile, ID " + id);
            var r8 = TrpFile.Save(f, sf4.Mtime, e8, false, () => false);
            Ok(r8.Ok, "salvato: " + (r8.Ok ? r8.Validation : r8.Detail));
            var sf5 = TrpFile.Load(f);
            var np2 = sf5.Profiles.FirstOrDefault(p => p.Id == id);
            Ok(np2 != null && np2.Name == "Test Copy", "il nuovo profilo c'è e si chiama Test Copy");
            Ok(np2 != null && np2.CharStr("FN") == srcP.CharStr("FN") + "X", "la copia include le modifiche non salvate dell'origine");
            Ok(sf5.Profiles.Count == sf4.Profiles.Count, "profili: " + sf5.Profiles.Count);
            Ok(np2 != null && np2.Blocks.Values.All(b => b.Err == ""), "il nuovo profilo si rilegge senza errori");

            Console.WriteLine("== 5. nome del profilo e array (slider)");
            var p9 = sf5.Profiles.First(p => p.Id == id);
            p9.Name = "Renamed \"X\"";
            var ps = p9.Chars.Get("PS");
            if (ps == null) { ps = LNode.Table(); p9.Chars.Set("PS", ps); }
            ps.Items.Add(new LItem { Val = LNode.Make("ID", 3, "V2", 7) });
            var e9 = TrpFile.BuildEdits(sf5.Profiles);
            var r9 = TrpFile.Save(f, sf5.Mtime, e9, false, () => false);
            Ok(r9.Ok, "salvati nome e slider: " + string.Join("; ", r9.Applied));
            var sf6 = TrpFile.Load(f);
            var p10 = sf6.Profiles.First(p => p.Id == id);
            Ok(p10.Name == "Renamed \"X\"" && p10.Chars.Get("PS").ArrayItems().Last().Val.GetNum("V2") == 7, "riletti correttamente");

            Console.WriteLine("== 5b. About: template, backgrounds, template 2 blocks, template 3 sections");
            {
                var sa = TrpFile.Load(f);
                var pa = sa.Profiles.First(p => !p.IsDefault && p.Node("about") != null);
                var ab = pa.Node("about");
                ab.SetNum("TE", 2); ab.SetNum("BK", 7);
                var aboutT2 = ab.Get("T2"); if (aboutT2 == null) { aboutT2 = LNode.Table(); ab.Set("T2", aboutT2); }
                int n2 = aboutT2.ArrayItems().Count;
                aboutT2.Items.Add(new LItem { Val = LNode.Make("TX", "Block \"one\"\nline 2", "IC", "inv_misc_book_09", "BK", 12) });
                aboutT2.Items.Add(new LItem { Val = LNode.Make("TX", "Block two", "IC", "135975", "BK", 3) });
                var aboutT3 = ab.Get("T3"); if (aboutT3 == null) { aboutT3 = LNode.Table(); ab.Set("T3", aboutT3); }
                var ph = aboutT3.Get("PH"); if (ph == null) { ph = LNode.Table(); aboutT3.Set("PH", ph); }
                ph.SetStr("TX", "Tall {col:ff0000}red{/col}"); ph.SetStr("IC", "inv_misc_head_human_01"); ph.SetNum("BK", 20);
                var ea = TrpFile.BuildEdits(sa.Profiles);
                Ok(ea.Count == 1 && ea[0].Key == "about", "one edit, about block");
                var ra = TrpFile.Save(f, sa.Mtime, ea, false, () => false);
                Ok(ra.Ok, "saved: " + (ra.Ok ? ra.Validation : ra.Error + " " + ra.Detail));
                var sb = TrpFile.Load(f);
                var pb = sb.Profiles.First(p => p.Id == pa.Id);
                var bb = pb.Node("about");
                var items = bb.Get("T2").ArrayItems();
                Ok(bb.GetNum("TE") == 2 && bb.GetNum("BK") == 7, "TE and BK read back");
                Ok(items.Count == n2 + 2 && items[n2].Val.GetStr("TX") == "Block \"one\"\nline 2" && items[n2].Val.GetNum("BK") == 12 && items[n2 + 1].Val.GetStr("IC") == "135975", "template 2 blocks read back");
                var pb3 = bb.Get("T3").Get("PH");
                Ok(pb3.GetStr("TX") == "Tall {col:ff0000}red{/col}" && pb3.GetNum("BK") == 20 && pb3.GetStr("IC") == "inv_misc_head_human_01", "template 3 section read back");
                Ok(pb.Blocks.Values.All(x => x.Err == ""), "profile re-reads without errors");
                var parts = Trp.AboutParts(pb);
                Ok(parts.Count == n2 + 2 && parts[n2].Text.StartsWith("Block"), "AboutParts follows the template (" + parts.Count + " parts)");
            }

            DeleteAndDuplicate(f);
            NotesStyleCompanions(f);
            ImportExport(f, work);
            CharacterProfiles(f);
            Stress(src, work);

            if (iconPath != null)
            {
                Console.WriteLine("== 6. checks");
                var icons = IconList.Load(iconPath); Ok(icons.Names.Length > 1000, "icons: " + icons.Names.Length);
                var sfr = TrpFile.Load(src);
                foreach (var p in sfr.Profiles)
                {
                    var cs = Checker.Run(p, icons);
                    Console.WriteLine("  " + p.Label + ": " + cs.Count(c => c.Level == "err") + " errors, " + cs.Count(c => c.Level == "warn") + " checks");
                    foreach (var c in cs.Where(c => c.Level != "info")) Console.WriteLine("      " + c.Level + ": " + c.Msg);
                }
                // deliberately broken profile: every check must fire
                var bp = sfr.Profiles.First(p => !p.IsDefault && p.Chars != null && p.Node("about") != null);
                bp.Chars.SetStr("IC", "zz_no_such_icon");
                bp.Chars.SetStr("EH", "xyz");
                bp.Chars.SetStr("FN", "");
                var bps = bp.Chars.Get("PS"); if (bps == null) { bps = LNode.Table(); bp.Chars.Set("PS", bps); }
                bps.Items.Add(new LItem { Val = LNode.Make("ID", 2, "V2", 5) });
                bps.Items.Add(new LItem { Val = LNode.Make("ID", 2, "V2", 25) });
                var t1 = bp.Node("about").Get("T1"); if (t1 == null) { t1 = LNode.Table(); bp.Node("about").Set("T1", t1); }
                t1.SetStr("TX", (t1.GetStr("TX") ?? "") + "\n{h1}open{col:ff0000}x {icon:zz_bad_icon:24} {col:zzz}y{/col} {link*www.example.com*z}");
                var bc = Checker.Run(bp, icons);
                foreach (var c in bc) Console.WriteLine("      broken " + c.Level + ": " + c.Msg);
                Func<string, bool> has = s => bc.Any(c => c.Msg.Contains(s));
                Ok(has("zz_no_such_icon"), "check: profile icon not found");
                Ok(has("zz_bad_icon"), "check: About icon not found");
                Ok(has("Eye color"), "check: invalid hex color");
                Ok(has("first name"), "check: empty first name");
                Ok(has("Duplicate trait"), "check: duplicate trait");
                Ok(has("out of range"), "check: trait value out of range");
                Ok(has("{h1}"), "check: unclosed {h1}");
                Ok(has("{col} tags"), "check: unbalanced {col}");
                Ok(has("invalid color"), "check: invalid {col:} color");
                Ok(has("link without"), "check: link without http");
            }
            Console.WriteLine(fails == 0 ? "TUTTO OK" : fails + " FALLITI");
            return fails;
        }
        static void NotesStyleCompanions(string f)
        {
            Console.WriteLine("== 5d. roleplay style, notes, companion profiles");
            var s0 = TrpFile.Load(f);
            var before = File.ReadAllText(f);
            Ok(s0.HasCompanionList && s0.AccountNotes != null, "companion list and account notes found (" + s0.Companions.Count + " companions)");
            var pc = s0.Profiles.First(p => !p.IsDefault && p.Node("misc") != null && p.B("notes") != null);
            var other = s0.Profiles.First(p => p != pc);
            var misc = pc.Node("misc"); var mv = pc.B("misc").OrigV;
            var st = misc.Get("ST"); if (st == null) { st = LNode.Table(); misc.Set("ST", st); }
            st.SetNum("4", 3); st.SetNum("6", 1);
            pc.B("notes").Node.SetStr(other.Id, "About \"them\"\nline 2 àè");
            pc.B("notes").Node.SetStr(pc.Id, "About myself");
            s0.AccountNotes.B("notes").Node.SetStr(other.Id, "Account note \\ back");
            var e0 = TrpFile.BuildEdits(s0.All);
            Ok(e0.Any(e => e.Key == "misc") && e0.Any(e => e.Key == "notes" && e.PKind == "char") && e0.Any(e => e.PKind == "account"), "edits: " + string.Join(", ", e0.Select(e => e.PKind + "/" + e.Kind + "/" + e.Key)));
            var r0 = TrpFile.Save(f, s0.Mtime, e0, false, () => false);
            Ok(r0.Ok, "saved: " + (r0.Ok ? r0.Validation + " · " + string.Join("; ", r0.Applied) : r0.Error + " " + r0.Detail));
            var s1 = TrpFile.Load(f);
            var p1 = s1.Profiles.First(p => p.Id == pc.Id);
            Ok(p1.Node("misc").Get("ST").GetNum("4") == 3 && p1.Node("misc").Get("ST").GetNum("6") == 1, "roleplay style read back");
            Ok(p1.B("misc").OrigV == mv + 1, "misc v " + mv + " → " + p1.B("misc").OrigV);
            Ok(p1.B("notes").Orig != null && p1.Node("notes").GetStr(other.Id) == "About \"them\"\nline 2 àè" && p1.Node("notes").GetStr(pc.Id) == "About myself", "profile notes read back");
            Ok(p1.Node("notes").GetNum("v") == null, "notes have no version number");
            Ok(s1.AccountNotes.Node("notes").GetStr(other.Id) == "Account note \\ back", "account notes read back");
            Ok(s1.All.All(p => p.Blocks.Values.All(b => b.Err == "")), "file re-reads without errors");

            Console.WriteLine("== 5e. companion profiles");
            var s2 = TrpFile.Load(f);
            var cid = TrpFile.NewId(s2.Profiles.Concat(s2.Companions));
            var np = TrpFile.NewCompanion(cid, "Ember \"the cat\"", "inv_box_petcarrier_01");
            np.Node("data").SetStr("TI", "Loyal companion");
            np.Node("data").SetStr("TX", "{h1:c}Ember{/h1}\nA small cat.");
            np.Node("data").SetStr("NH", "ff8800");
            np.Node("PE").Set("1", LNode.Make("AC", true, "TI", "Purrs", "IC", "inv_misc_questionmark", "TX", "Loudly"));
            s2.Companions.Add(np);
            var e2 = TrpFile.BuildEdits(s2.All);
            Ok(e2.Count == 1 && e2[0].Kind == "newProfile" && e2[0].PKind == "comp", "one new companion profile");
            var r2 = TrpFile.Save(f, s2.Mtime, e2, false, () => false);
            Ok(r2.Ok, "saved: " + (r2.Ok ? r2.Validation : r2.Error + " " + r2.Detail));
            // the game links it to a battle pet (simulated by editing the file text)
            var lines = File.ReadAllText(f).Split(new[] { "\r\n" }, StringSplitOptions.None).ToList();
            var s3 = TrpFile.Load(f);
            var c3 = s3.Companions.First(p => p.Id == cid);
            int li = Lua.FindChild(lines, c3.S, c3.E, "[\"links\"] = {", null);
            lines.Insert(li + 1, "[\"Fluffy\"] = \"BATTLE_PET\",");
            File.WriteAllText(f, string.Join("\r\n", lines), new UTF8Encoding(false));
            var s4 = TrpFile.Load(f);
            var c4 = s4.Companions.First(p => p.Id == cid);
            Ok(c4.Name == "Ember \"the cat\"" && c4.Node("data").GetStr("NA") == "Ember \"the cat\"" && c4.Node("data").GetStr("TI") == "Loyal companion", "new companion read back");
            Ok(c4.Node("PE").Get("1").GetStr("TI") == "Purrs" && c4.Node("data").GetStr("NH") == "ff8800", "glance and name color read back");
            Ok(c4.Links != null && c4.Links.GetStr("Fluffy") == "BATTLE_PET", "link read");
            var dv = c4.B("data").OrigV;
            c4.Node("data").SetStr("TI", "Very loyal");
            var dupe = TrpFile.CloneProfile(s4, c4, TrpFile.NewId(s4.Profiles.Concat(s4.Companions)), "Ember copy");
            s4.Companions.Add(dupe);
            var e4 = TrpFile.BuildEdits(s4.All);
            Ok(e4.Count == 2, "edits: " + string.Join(", ", e4.Select(e => e.Kind + "/" + e.Key)));
            var r4 = TrpFile.Save(f, s4.Mtime, e4, false, () => false);
            Ok(r4.Ok, "saved: " + (r4.Ok ? r4.Validation : r4.Error + " " + r4.Detail));
            var s5 = TrpFile.Load(f);
            var c5 = s5.Companions.First(p => p.Id == cid);
            Ok(c5.Node("data").GetStr("TI") == "Very loyal" && c5.B("data").OrigV == dv + 1, "data edited, v " + dv + " → " + c5.B("data").OrigV);
            Ok(c5.Links.GetStr("Fluffy") == "BATTLE_PET", "links kept");
            var d5 = s5.Companions.First(p => p.Id == dupe.Id);
            Ok(d5.Name == "Ember copy" && d5.Node("data").GetStr("TI") == "Very loyal" && (d5.Links == null || d5.Links.KeyedItems().Count == 0), "copy without links");
            c5.Deleted = true;
            var r6 = TrpFile.Save(f, s5.Mtime, TrpFile.BuildEdits(s5.All), false, () => false);
            Ok(r6.Ok, "companion deleted: " + (r6.Ok ? r6.Validation : r6.Error + " " + r6.Detail));
            var s6 = TrpFile.Load(f);
            Ok(!s6.Companions.Any(p => p.Id == cid) && s6.Companions.Any(p => p.Id == dupe.Id), "deleted companion gone, copy still there");
            Ok(s6.Profiles.Count == s0.Profiles.Count, "character profiles untouched (" + s6.Profiles.Count + ")");

            // account notes changed on disk: refused
            var s7 = TrpFile.Load(f);
            s7.AccountNotes.Node("notes").SetStr(other.Id, "mine");
            var e7 = TrpFile.BuildEdits(s7.All);
            var s8 = TrpFile.Load(f);
            s8.AccountNotes.Node("notes").SetStr(other.Id, "changed elsewhere");
            System.Threading.Thread.Sleep(20);
            Ok(TrpFile.Save(f, s8.Mtime, TrpFile.BuildEdits(s8.All), false, () => false).Ok, "simulated change of the account notes on disk");
            var bytes = File.ReadAllBytes(f);
            var r7 = TrpFile.Save(f, s7.Mtime, e7, true, () => false);
            Ok(!r7.Ok && r7.Error == "conflict", "account notes changed on disk → refused (" + r7.Error + ")");
            Ok(File.ReadAllBytes(f).SequenceEqual(bytes), "file untouched by the refused save");

            // links edited in the editor: add a mount, a battle pet with a tricky name, move one between profiles, unlink
            var s9 = TrpFile.Load(f);
            var d9 = s9.Companions.First(p => p.Id == dupe.Id);
            var c9 = TrpFile.NewCompanion(TrpFile.NewId(s9.Profiles.Concat(s9.Companions)), "Horse", "inv_box_petcarrier_01");
            c9.Links.SetStr("Shadow", "PET");
            s9.Companions.Add(c9);
            d9.Links.SetStr("41252", "MOUNT");
            d9.Links.SetStr("Mr. \"Wiggles\" àè", "BATTLE_PET");
            var e9 = TrpFile.BuildEdits(s9.All);
            Ok(e9.Any(e => e.Key == "links" && e.PKind == "comp"), "links edits: " + string.Join(", ", e9.Select(e => e.Kind + "/" + e.Key)));
            var r9 = TrpFile.Save(f, s9.Mtime, e9, false, () => false);
            Ok(r9.Ok, "links saved: " + (r9.Ok ? r9.Validation : r9.Error + " " + r9.Detail));
            var s10 = TrpFile.Load(f);
            var d10 = s10.Companions.First(p => p.Id == dupe.Id);
            var c10 = s10.Companions.First(p => p.Id == c9.Id);
            Ok(d10.Links.GetStr("41252") == "MOUNT" && d10.Links.GetStr("Mr. \"Wiggles\" àè") == "BATTLE_PET" && c10.Links.GetStr("Shadow") == "PET", "links read back");
            Ok(d10.Links.GetNum("v") == null && d10.B("data").OrigV == s9.Companions.First(p => p.Id == dupe.Id).B("data").OrigV, "links have no version number; data untouched");
            // move "Shadow" from Horse to the copy, unlink the mount
            c10.Links.Remove("Shadow"); d10.Links.SetStr("Shadow", "PET"); d10.Links.Remove("41252");
            var r10 = TrpFile.Save(f, s10.Mtime, TrpFile.BuildEdits(s10.All), false, () => false);
            Ok(r10.Ok, "link moved and unlinked: " + (r10.Ok ? r10.Validation : r10.Error + " " + r10.Detail));
            var s11 = TrpFile.Load(f);
            var d11 = s11.Companions.First(p => p.Id == dupe.Id); var c11 = s11.Companions.First(p => p.Id == c9.Id);
            Ok(d11.Links.GetStr("Shadow") == "PET" && d11.Links.Get("41252") == null && c11.Links.KeyedItems().Count == 0, "Shadow now on the copy only, mount gone");
            Ok(s11.All.All(p => p.Blocks.Values.All(b => b.Err == "")), "file re-reads without errors");
            // links changed on disk meanwhile: refused
            var s12 = TrpFile.Load(f); s12.Companions.First(p => p.Id == dupe.Id).Links.SetStr("Mine", "PET");
            var e12 = TrpFile.BuildEdits(s12.All);
            var s13 = TrpFile.Load(f); s13.Companions.First(p => p.Id == dupe.Id).Links.SetStr("Theirs", "PET");
            System.Threading.Thread.Sleep(20);
            Ok(TrpFile.Save(f, s13.Mtime, TrpFile.BuildEdits(s13.All), false, () => false).Ok, "simulated change of the links on disk");
            var bytes2 = File.ReadAllBytes(f);
            var r12 = TrpFile.Save(f, s12.Mtime, e12, true, () => false);
            Ok(!r12.Ok && r12.Error == "conflict", "links changed on disk → refused (" + r12.Error + ")");
            Ok(File.ReadAllBytes(f).SequenceEqual(bytes2), "file untouched by the refused save");
        }

        // order-preserving canonical text of a value; array items get the keys 1, 2, 3...
        static string Canon(LNode n)
        {
            if (n == null) return "nil";
            if (n.Kind == LKind.Str) return "s:" + Lua.Encode(n.S);
            if (n.Kind == LKind.Num) return "n:" + n.N.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (n.Kind == LKind.Bool) return n.B ? "true" : "false";
            var sb = new StringBuilder("{"); int idx = 0;
            foreach (var it in n.Items)
            {
                var k = it.KeyRaw == null ? "[" + (++idx) + "]" : Lua.MakeKey(it.Key);
                sb.Append(k).Append('=').Append(Canon(it.Val)).Append(';');
            }
            return sb.Append('}').ToString();
        }

        static void ImportExport(string f, string work)
        {
            Console.WriteLine("== 8. export / import (Total RP 3's export format)");
            var s0 = TrpFile.Load(f);
            var before = File.ReadAllText(f);
            var addon = new AddonInfo { Version = 173, Display = "3.5.7", Flavor = "Retail" };
            var all = s0.Profiles.Concat(s0.Companions).Where(p => p.Blocks.Values.All(b => b.Err == "")).ToList();
            Ok(all.Count == s0.Profiles.Count + s0.Companions.Count, "every profile readable (" + all.Count + ", " + s0.Companions.Count + " companions)");
            int good = 0;
            foreach (var p in all)
            {
                var txt = Exchange.Export(new[] { p }, addon, new DateTime(2026, 1, 2, 3, 4, 5));
                var items = Exchange.Read(txt);
                var sh = Exchange.SharedPart(p);
                bool same = items.Count == 1 && items[0].Problem == null && items[0].Name == p.Name && items[0].Kind == p.Kind
                    && items[0].SourceId == p.Id && items[0].Version == 173 && items[0].Flavor == "Retail" && items[0].Exported == "2026-01-02 03:04:05";
                if (same) foreach (var it in sh.Items.Where(i => (string)i.Key != "profileName")) same &= Canon(items[0].Data.Get(it.Key)) == Canon(it.Val);
                if (same) good++; else Console.WriteLine("      differs: " + p.Label + (items.Count > 0 && items[0].Problem != null ? " — " + items[0].Problem : ""));
            }
            Ok(good == all.Count, "each profile alone: export → read gives the same data (" + good + "/" + all.Count + ")");
            var p0 = s0.Profiles.First(p => !p.IsDefault && p.B("notes") != null);
            p0.B("notes").Node.SetStr(p0.Id, "PRIVATE NOTE");
            Ok(!Exchange.Export(new[] { p0 }, addon, DateTime.Now).Contains("PRIVATE") && Canon(Exchange.SharedPart(p0)).IndexOf("PRIVATE", StringComparison.Ordinal) < 0 && Exchange.SharedPart(p0).Get("notes") == null, "private notes are not exported");
            p0.B("notes").Node.Remove(p0.Id);
            var c0 = s0.Companions.FirstOrDefault(c => c.Links != null && c.Links.KeyedItems().Count > 0);
            if (c0 != null) Ok(Exchange.SharedPart(c0).Get("links") == null, "companion links are not exported");

            var txtAll = Exchange.Export(all, addon, DateTime.Now);
            File.WriteAllText(Path.Combine(work, "export-all.txt"), txtAll, new UTF8Encoding(false));
            Console.WriteLine("  wrote export-all.txt (" + txtAll.Length + " characters; checked independently by verify_export.py)");
            var itemsAll = Exchange.Read(txtAll);
            Ok(itemsAll.Count == all.Count && itemsAll.All(i => i.Problem == null), "export of all profiles read back: " + itemsAll.Count + " blocks");
            Ok(Exchange.Read(txtAll.Replace("\n", "\r\n")).Count(i => i.Problem == null) == all.Count, "Windows line endings are accepted");

            // import everything as new profiles, save, read back
            var s1 = TrpFile.Load(f);
            var added = new List<Tuple<Profile, ImportItem>>();
            foreach (var it in itemsAll)
            {
                var list = it.Kind == "comp" ? s1.Companions : s1.Profiles;
                var nm = it.Name; for (int i = 2; list.Any(q => q.Name == nm); i++) nm = it.Name + " (" + i + ")";
                var np = Exchange.MakeProfile(it, TrpFile.NewId(s1.Profiles.Concat(s1.Companions)), nm);
                list.Add(np); added.Add(Tuple.Create(np, it));
            }
            var e1 = TrpFile.BuildEdits(s1.All);
            Ok(e1.Count == all.Count && e1.All(e => e.Kind == "newProfile"), "edits: " + e1.Count + " new profiles");
            var r1 = TrpFile.Save(f, s1.Mtime, e1, false, () => false);
            Ok(r1.Ok, "imported profiles saved: " + (r1.Ok ? r1.Validation : r1.Error + " " + r1.Detail + " " + string.Join(" / ", r1.Messages)));
            var s2 = TrpFile.Load(f);
            Ok(s2.Profiles.Count == s0.Profiles.Count * 2 && s2.Companions.Count == s0.Companions.Count * 2, "profile count doubled (" + s2.Profiles.Count + " + " + s2.Companions.Count + ")");
            Ok(s2.All.All(p => p.Blocks.Values.All(b => b.Err == "")), "file re-reads without errors");
            int same2 = 0;
            foreach (var a in added)
            {
                var q = (a.Item2.Kind == "comp" ? s2.Companions : s2.Profiles).FirstOrDefault(x => x.Id == a.Item1.Id);
                var src = all.First(x => x.Id == a.Item2.SourceId);
                bool ok = q != null && q.Name == a.Item1.Name;
                if (ok) { var sq = Exchange.SharedPart(q); var ss = Exchange.SharedPart(src); foreach (var it in ss.Items.Where(i => (string)i.Key != "profileName")) ok &= Canon(sq.Get(it.Key)) == Canon(it.Val); }
                if (ok && q.Comp) ok = q.Links != null && q.Links.KeyedItems().Count == 0;
                if (ok) same2++; else Console.WriteLine("      differs after saving: " + a.Item1.Label);
            }
            Ok(same2 == added.Count, "every imported profile, saved and read back, equals its source (" + same2 + "/" + added.Count + ")");
            var oldLines = before.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var nowText = File.ReadAllText(f);
            Ok(s0.Profiles.Concat(s0.Companions).All(p => nowText.Contains(string.Join("\r\n", oldLines.Skip(p.S).Take(p.E - p.S + 1)))), "existing profiles unchanged byte for byte");

            // damaged or foreign input: reported, never an exception
            var one = Exchange.Export(new[] { all[0] }, addon, DateTime.Now);
            var lines = one.Split('\n').ToList(); lines[lines.Count - 3] = lines[lines.Count - 3].Substring(0, 10);
            var cut = Exchange.Read(string.Join("\n", lines));
            Ok(cut.Count == 1 && cut[0].Problem != null, "cut-short export → problem reported (" + (cut.Count > 0 ? cut[0].Problem : "") + ")");
            Ok(Exchange.Read("hello world").Count == 0, "plain text → nothing found");
            var foreign = Exchange.Read("-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----");
            Ok(foreign.Count == 1 && foreign[0].Problem != null, "other PEM block → problem reported");
            var ace = Exchange.Read("^1^T^SprofileName^Sx^t^^");
            Ok(ace.Count == 1 && ace[0].Problem != null && ace[0].Problem.Contains("older"), "older (Ace) export → explained");
            var bomb = Convert.ToBase64String(Exchange.Deflate(new byte[40 * 1024 * 1024]));
            var big = Exchange.Read("-----BEGIN TRP3 PROFILE-----\n\n" + bomb + "\n-----END TRP3 PROFILE-----");
            Ok(big.Count == 1 && big[0].Problem != null, "oversized data → refused (" + (big.Count > 0 ? big[0].Problem : "") + ")");

            // what the game may write: zlib or raw deflate, byte strings, arrays, half/single floats
            var pack = new byte[] {
                0x83, 0x18, 0xAD, 0x6F, (byte)'1', (byte)'2', (byte)'3', (byte)'4', (byte)'5', (byte)'6', (byte)'7', (byte)'8', (byte)'9', (byte)'0', (byte)'a', (byte)'b', (byte)'c', (byte)'d', (byte)'e',
                0xA2, 0x6B, (byte)'p', (byte)'r', (byte)'o', (byte)'f', (byte)'i', (byte)'l', (byte)'e', (byte)'N', (byte)'a', (byte)'m', (byte)'e', 0x43, (byte)'B', (byte)'o', (byte)'b',
                0x66, (byte)'p', (byte)'l', (byte)'a', (byte)'y', (byte)'e', (byte)'r', 0xA1,
                0x6F, (byte)'c', (byte)'h', (byte)'a', (byte)'r', (byte)'a', (byte)'c', (byte)'t', (byte)'e', (byte)'r', (byte)'i', (byte)'s', (byte)'t', (byte)'i', (byte)'c', (byte)'s', 0xA3,
                0x62, (byte)'F', (byte)'N', 0x42, (byte)'B', (byte)'o',
                0x62, (byte)'M', (byte)'I', 0x82, 0xA1, 0x62, (byte)'N', (byte)'A', 0x61, (byte)'x', 0xF9, 0x3E, 0x00,
                0x62, (byte)'H', (byte)'E', 0xFA, 0x3F, 0xE2, 0x8F, 0x5C };
            var deflated = Exchange.Deflate(pack);
            var zl = new List<byte> { 0x78, 0x9C }; zl.AddRange(deflated); uint a1 = 1, a2 = 0; foreach (var bt in pack) { a1 = (a1 + bt) % 65521; a2 = (a2 + a1) % 65521; } var ad = (a2 << 16) | a1; zl.AddRange(new[] { (byte)(ad >> 24), (byte)(ad >> 16), (byte)(ad >> 8), (byte)ad });
            foreach (var variant in new[] { deflated, zl.ToArray() })
            {
                var g = Exchange.Read("Some chat text before\n-----BEGIN TRP3 PROFILE-----\nName: Bob\nFlavor: Retail\n\n" + Convert.ToBase64String(variant) + "\n-----END TRP3 PROFILE-----\nafter");
                var ch = g.Count == 1 && g[0].Problem == null ? g[0].Data.Get("player").Get("characteristics") : null;
                Ok(ch != null && g[0].Name == "Bob" && g[0].Version == 173 && g[0].SourceId == "1234567890abcde" && ch.GetStr("FN") == "Bo"
                    && ch.Get("MI").Get(1.0) != null && ch.Get("MI").Get(1.0).GetStr("NA") == "x" && ch.Get("MI").GetNum(2.0) == 1.5 && Math.Abs((ch.GetNum("HE") ?? 0) - 1.77) < 1e-6,
                    (variant == deflated ? "raw deflate" : "zlib") + " + byte strings, arrays, half and single floats: read" + (g.Count > 0 && g[0].Problem != null ? " — " + g[0].Problem : ""));
            }
        }

        static void CharacterProfiles(string f)
        {
            Console.WriteLine("== 9. which profile each character uses (TRP3_Characters)");
            var s0 = TrpFile.Load(f);
            Ok(s0.Characters.Count > 0, "characters read: " + s0.Characters.Count);
            var c0 = s0.Characters.First(c => c.ProfileId != null);
            var target = s0.Profiles.First(p => !p.IsDefault && p.Id != c0.ProfileId);
            var before = File.ReadAllText(f).Split(new[] { "\r\n" }, StringSplitOptions.None);
            c0.ProfileId = target.Id;
            Ok(s0.Chars[target.Id].Contains(c0.Key), "the change shows in \"Used by\" before saving");
            var e0 = TrpFile.BuildEdits(s0.All); e0.AddRange(TrpFile.CharEdits(s0));
            Ok(e0.Count == 1 && e0[0].Kind == "charProfile", "one edit: " + string.Join(", ", e0.Select(e => e.Kind)));
            var r0 = TrpFile.Save(f, s0.Mtime, e0, false, () => false);
            Ok(r0.Ok, "saved: " + (r0.Ok ? r0.Validation + " · " + string.Join("; ", r0.Applied) : r0.Error + " " + r0.Detail));
            var after = File.ReadAllText(f).Split(new[] { "\r\n" }, StringSplitOptions.None);
            int diff = 0; for (int i = 0; i < Math.Min(before.Length, after.Length); i++) if (before[i] != after[i]) diff++;
            Ok(before.Length == after.Length && diff == 1, "exactly one line changed (" + diff + ")");
            var s1 = TrpFile.Load(f);
            Ok(s1.Characters.First(c => c.Key == c0.Key).ProfileId == target.Id, "read back: " + c0.Key + " → " + target.Label);

            // a new profile and a character using it, in the same save
            var np = TrpFile.CloneProfile(s1, target, TrpFile.NewId(s1.Profiles), "For " + c0.Key);
            s1.Profiles.Add(np);
            s1.Characters.First(c => c.Key == c0.Key).ProfileId = np.Id;
            var e1 = TrpFile.BuildEdits(s1.All); e1.AddRange(TrpFile.CharEdits(s1));
            var r1 = TrpFile.Save(f, s1.Mtime, e1, false, () => false);
            Ok(r1.Ok, "new profile + character switched to it: " + (r1.Ok ? r1.Validation : r1.Error + " " + r1.Detail));
            var s2 = TrpFile.Load(f);
            Ok(s2.Characters.First(c => c.Key == c0.Key).ProfileId == np.Id && s2.Profiles.Any(p => p.Id == np.Id), "read back");

            // a character entry without a profileID line: the line is added
            var L = File.ReadAllText(f).Split(new[] { "\r\n" }, StringSplitOptions.None).ToList();
            int cs = L.IndexOf("TRP3_Characters = {");
            L.InsertRange(cs + 1, new[] { "[\"Newcomer-Some Realm\"] = {", "[\"lastLanguage\"] = 7,", "}," });
            File.WriteAllText(f, string.Join("\r\n", L), new UTF8Encoding(false));
            var s3 = TrpFile.Load(f);
            var nc = s3.Characters.FirstOrDefault(c => c.Key == "Newcomer-Some Realm");
            Ok(nc != null && nc.ProfileId == null, "character without a profile listed");
            nc.ProfileId = target.Id;
            var r3 = TrpFile.Save(f, s3.Mtime, TrpFile.CharEdits(s3), false, () => false);
            Ok(r3.Ok, "profile line added: " + (r3.Ok ? r3.Validation : r3.Error + " " + r3.Detail));
            var s4 = TrpFile.Load(f);
            var nc4 = s4.Characters.First(c => c.Key == "Newcomer-Some Realm");
            Ok(nc4.ProfileId == target.Id && File.ReadAllText(f).Contains("[\"Newcomer-Some Realm\"] = {\r\n[\"profileID\"] = \"" + target.Id + "\",\r\n[\"lastLanguage\"] = 7,"), "read back, other fields kept");

            // protections
            var s5 = TrpFile.Load(f); s5.Characters.First(c => c.Key == c0.Key).ProfileId = target.Id;
            var e5 = TrpFile.CharEdits(s5);
            var s6 = TrpFile.Load(f); s6.Characters.First(c => c.Key == c0.Key).ProfileId = s6.Profiles.First(p => p.IsDefault).Id;
            System.Threading.Thread.Sleep(20);
            Ok(TrpFile.Save(f, s6.Mtime, TrpFile.CharEdits(s6), false, () => false).Ok, "simulated change in game");
            var bytes = File.ReadAllBytes(f);
            var r5 = TrpFile.Save(f, s5.Mtime, e5, true, () => false);
            Ok(!r5.Ok && r5.Error == "conflict", "character changed on disk → refused (" + r5.Error + ")");
            var ghost = new List<Edit> { new Edit { Kind = "charProfile", PKind = "character", Key = c0.Key, ProfileId = "0101010101ZZZZZ", Orig = File.ReadAllLines(f).First(l => l.StartsWith("[\"profileID\"]")), Text = "[\"profileID\"] = \"0101010101ZZZZZ\"," } };
            var r6 = TrpFile.Save(f, File.GetLastWriteTimeUtc(f).Ticks, ghost, true, () => false);
            Ok(!r6.Ok && r6.Error == "conflict", "profile that does not exist → refused (" + r6.Detail + ")");
            var forged = new List<Edit> { new Edit { Kind = "charProfile", PKind = "character", Key = c0.Key, ProfileId = target.Id, Orig = null, Text = "[\"profileID\"] = \"x\", [\"evil\"] = 1," } };
            var r7 = TrpFile.Save(f, File.GetLastWriteTimeUtc(f).Ticks, forged, true, () => false);
            Ok(!r7.Ok && (r7.Error == "bad" || r7.Error == "invalid"), "malformed character edit → refused (" + r7.Error + ")");
            var forged2 = new List<Edit> { new Edit { Kind = "charProfile", PKind = "character", Key = c0.Key, ProfileId = target.Id, Orig = null, Text = "[\"profileID\"] = \"" + s0.Profiles.First(p => p.IsDefault).Id + "\"," } };
            var r8 = TrpFile.Save(f, File.GetLastWriteTimeUtc(f).Ticks, forged2, true, () => false);
            Ok(!r8.Ok && r8.Error == "bad", "edit whose text names another profile → refused (" + r8.Error + ")");
            Ok(File.ReadAllBytes(f).SequenceEqual(bytes), "file untouched by the refused saves");
        }

        static void DeleteAndDuplicate(string f)
        {
            Console.WriteLine("== 5c. delete and duplicate profiles");
            var sd = TrpFile.Load(f);
            int before = sd.Profiles.Count;
            var victim = sd.Profiles.First(p => !p.IsDefault && p.Name != "Default profile");
            var keepIds = sd.Profiles.Where(p => p != victim).Select(p => p.Id).ToList();
            var otherText = sd.Profiles.Where(p => p != victim).ToDictionary(p => p.Id, p => string.Join(Lua.NL, p.SrcLines.Skip(p.S).Take(p.E - p.S + 1)));
            victim.Chars.SetStr("CU", "edited before delete");
            var dupe = TrpFile.CloneProfile(sd, victim, TrpFile.NewId(sd.Profiles), victim.Label + " (copy)");
            sd.Profiles.Add(dupe);
            victim.Deleted = true;
            var ed = TrpFile.BuildEdits(sd.Profiles);
            Ok(ed.Count == 2 && ed.Any(x => x.Kind == "deleteProfile" && x.ProfileId == victim.Id) && ed.Any(x => x.Kind == "newProfile"), "edits: delete + duplicate (" + string.Join(", ", ed.Select(x => x.Kind)) + ")");
            var rd = TrpFile.Save(f, sd.Mtime, ed, false, () => false);
            Ok(rd.Ok, "saved: " + (rd.Ok ? rd.Validation : rd.Error + " " + rd.Detail));
            var se = TrpFile.Load(f);
            Ok(!se.Profiles.Any(p => p.Id == victim.Id), "deleted profile is gone");
            Ok(se.Profiles.Count == before, "profile count: " + se.Profiles.Count + " (one deleted, one duplicated)");
            var copy = se.Profiles.FirstOrDefault(p => p.Id == dupe.Id);
            Ok(copy != null && copy.Name == victim.Label + " (copy)" && copy.CharStr("CU") == "edited before delete", "duplicate kept, with the source's unsaved changes");
            Ok(keepIds.All(id => se.Profiles.Any(p => p.Id == id && string.Join(Lua.NL, p.SrcLines.Skip(p.S).Take(p.E - p.S + 1)) == otherText[id])), "all other profiles byte-identical");
            Ok(se.Profiles.All(p => p.Blocks.Values.All(b => b.Err == "")), "file re-reads without errors");
            var def = se.Profiles.FirstOrDefault(p => p.IsDefault);
            if (def != null)
            {
                def.Deleted = true;
                Ok(TrpFile.BuildEdits(se.Profiles).Count == 0, "the default profile is never deleted");
                def.Deleted = false;
            }
            var sf = TrpFile.Load(f);
            var v2 = sf.Profiles.First(p => !p.IsDefault && p.Id != dupe.Id);
            v2.Deleted = true;
            var e2 = TrpFile.BuildEdits(sf.Profiles);
            System.Threading.Thread.Sleep(20);
            var other = TrpFile.Load(f);
            other.Profiles.First(p => p.Id == v2.Id).Chars.SetStr("CU", "changed elsewhere");
            Ok(TrpFile.Save(f, other.Mtime, TrpFile.BuildEdits(other.Profiles), false, () => false).Ok, "simulated change on disk");
            var bytes = File.ReadAllBytes(f);
            var r2 = TrpFile.Save(f, sf.Mtime, e2, true, () => false);
            Ok(!r2.Ok && r2.Error == "conflict", "deleting a profile changed on disk is refused (" + r2.Error + ")");
            Ok(File.ReadAllBytes(f).SequenceEqual(bytes), "file untouched by the refused delete");
        }
        // ------------------------------------------------------------------ stress: tricky text in every kind of field
        static string J(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (var ch in s)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 32 || ch > 126) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        static void Stress(string src, string work)
        {
            Console.WriteLine("== 7. stress (tricky strings everywhere; verified independently by verify.py)");
            Ok(Lua.Decode("\"\\195\\160 \\065\\066 caf\\195\\169\"") == "\u00e0 AB caf\u00e9", "\\ddd escapes decoded as UTF-8 bytes");
            Ok(Lua.Decode(Lua.Encode("ctl \u0001\u0007\u007f \u00e0 \"q\" \\")) == "ctl \u0001\u0007\u007f \u00e0 \"q\" \\", "encode/decode round trip with control characters");
            Ok(Lua.Decode("\"\\255\\254 x\"") == "\u00ff\u00fe x", "invalid UTF-8 escapes kept as single characters");
            var f = Path.Combine(work, "stress.lua");
            File.Copy(src, f, true);
            var sf = TrpFile.Load(f);
            var exp = new List<string>();
            Action<string[], string> expect = (path, v) => exp.Add("{\"path\":[" + string.Join(",", path.Select(x => x.StartsWith("#") ? x.Substring(1) : J(x))) + "],\"value\":" + v + "}");
            string[] tricky = {
                "Quote \" and backslash \\ and trailing backslash \\",
                "line1\nline2\n\n   indented\ttab",
                "Unicode \u00e0\u00e8\u00ec\u00f2\u00f9 \u00f1 \u00df \u03a9 \u6f22\u5b57 \U0001F642 \u2014 \u201ccurly\u201d \u2018single\u2019",
                "]] [[ -- not a comment {col:ff0000}x{/col} \\n literal, \"],\" = {",
                "",
                new string('x', 3000) + "\u00e0" + new string('y', 3000),
                "control \u0001 bell \u0007 del \u007f end",
                "\\\"\\\"\\\\",
            };
            var users = sf.Profiles.Where(p => !p.IsDefault && p.Chars != null && p.Node("character") != null && p.Node("about") != null && p.Node("misc") != null).Take(3).ToList();
            var a = users[0];
            var P = new Func<Profile, string, string[]>((pr, rest) => new[] { "TRP3_Profiles", pr.Id, "player" }.Concat(rest.Split('/').Select(x => x)).ToArray());
            // characteristics: every text field gets a tricky string
            var fields = new[] { "FN", "LN", "TI", "FT", "RA", "CL", "AG", "BP", "RE", "EC", "HE", "WE" };
            for (int i = 0; i < fields.Length; i++) { var v = tricky[i % tricky.Length]; a.Chars.SetStr(fields[i], v); expect(P(a, "characteristics/" + fields[i]), J(v)); }
            a.Node("character").SetStr("CU", tricky[0]); expect(P(a, "character/CU"), J(tricky[0]));
            a.Node("character").SetStr("CO", tricky[1]); expect(P(a, "character/CO"), J(tricky[1]));
            a.Node("character").SetNum("RP", 2); expect(P(a, "character/RP"), "2");
            // about: template 3 + all sections, T2 block, T1 text
            var ab = a.Node("about");
            ab.SetNum("TE", 3); expect(P(a, "about/TE"), "3");
            ab.SetNum("BK", 12); expect(P(a, "about/BK"), "12");
            var t3 = ab.Get("T3"); if (t3 == null) { t3 = LNode.Table(); ab.Set("T3", t3); }
            foreach (var k in new[] { "PH", "PS", "HI" })
            {
                var sec = t3.Get(k); if (sec == null) { sec = LNode.Table(); t3.Set(k, sec); }
                sec.SetStr("TX", tricky[2] + k); expect(P(a, "about/T3/" + k + "/TX"), J(tricky[2] + k));
                sec.SetNum("BK", 5); expect(P(a, "about/T3/" + k + "/BK"), "5");
            }
            var t1 = ab.Get("T1"); if (t1 == null) { t1 = LNode.Table(); ab.Set("T1", t1); }
            t1.SetStr("TX", tricky[3] + "\n" + tricky[5]); expect(P(a, "about/T1/TX"), J(tricky[3] + "\n" + tricky[5]));
            var t2 = ab.Get("T2"); if (t2 == null) { t2 = LNode.Table(); ab.Set("T2", t2); }
            int n2 = t2.ArrayItems().Count;
            t2.Items.Add(new LItem { Val = LNode.Make("TX", tricky[6], "IC", "inv_misc_book_09", "BK", 2) });
            expect(P(a, "about/T2/#" + (n2 + 1) + "/TX"), J(tricky[6].Replace("\r", "\n")));
            expect(P(a, "about/T2/#" + (n2 + 1) + "/IC"), J("inv_misc_book_09"));
            expect(P(a, "about/T2/#" + (n2 + 1) + "/BK"), "2");
            // misc: glance with tricky title/text
            var pe = a.Node("misc").Get("PE"); if (pe == null) { pe = LNode.Table(); a.Node("misc").Set("PE", pe); }
            pe.Set("5", LNode.Make("AC", true, "TI", tricky[7], "IC", "spell_holy_holybolt", "TX", tricky[1]));
            expect(P(a, "misc/PE/5/AC"), "true"); expect(P(a, "misc/PE/5/TI"), J(tricky[7])); expect(P(a, "misc/PE/5/TX"), J(tricky[1])); expect(P(a, "misc/PE/5/IC"), J("spell_holy_holybolt"));
            // profile rename with quotes and backslashes
            if (a.NameLine >= 0) { a.Name = "Renamed \"Q\" \\ \u00e0"; exp.Add("{\"path\":[\"TRP3_Profiles\"," + J(a.Id) + ",\"profileName\"],\"value\":" + J(a.Name) + "}"); }
            // second profile: duplicated, third: deleted
            var dupe = TrpFile.CloneProfile(sf, users[1], TrpFile.NewId(sf.Profiles), "Dupe \u00e8 \"x\"");
            sf.Profiles.Add(dupe);
            users[2].Deleted = true;
            var edits = TrpFile.BuildEdits(sf.Profiles);
            var r = TrpFile.Save(f, sf.Mtime, edits, false, () => false);
            Ok(r.Ok, "stress save: " + (r.Ok ? r.Validation : r.Error + " " + r.Detail + " " + string.Join(" / ", r.Messages)));
            var back = TrpFile.Load(f);
            var a2 = back.Profiles.First(x => x.Id == a.Id);
            Ok(fields.Select((k, i) => a2.CharStr(k) == tricky[i % tricky.Length].Replace("\r", "\n")).All(x => x), "all tricky characteristics read back by the app");
            Ok(back.Profiles.All(x => x.Blocks.Values.All(b => b.Err == "")), "every block re-reads without errors");
            var json = "{\"changed\":[" + string.Join(",", new[] { a.Id }.Select(J)) + "],\"new\":[" + J(dupe.Id) + "],\"newFrom\":" + J(users[1].Id) + ",\"newName\":" + J(dupe.Name)
                + ",\"deleted\":[" + J(users[2].Id) + "],\"expect\":[" + string.Join(",", exp) + "]}";
            File.WriteAllText(Path.Combine(work, "stress-expected.json"), json, new UTF8Encoding(false));
            Console.WriteLine("  wrote " + exp.Count + " expectations to stress-expected.json");
        }
    }
}

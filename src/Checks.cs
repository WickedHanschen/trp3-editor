// TRP3 helpers and the profile checks (generic, valid for any Total RP 3 profile).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Trp3Editor
{
    public sealed class Check
    {
        public string Level; // err | warn | info
        public string Msg;
        public Check(string lv, string m) { Level = lv; Msg = m; }
    }

    public sealed class Trait { public string Left, LeftIcon, Right, RightIcon; public Trait(string l, string li, string r, string ri) { Left = l; LeftIcon = li; Right = r; RightIcon = ri; } }

    public static class Trp
    {
        // Built-in TRP3 personality traits (icons from totalRP3\Resources\InterfaceIcons.lua)
        public static readonly SortedDictionary<int, Trait> Builtin = new SortedDictionary<int, Trait> {
            { 1, new Trait("Chaotic", "ability_rogue_wrongfullyaccused", "Lawful", "ability_paladin_sanctifiedwrath") },
            { 2, new Trait("Chaste", "inv_belt_27", "Lustful", "spell_shadow_summonsuccubus") },
            { 3, new Trait("Forgiving", "inv_rosebouquet01", "Vindictive", "ability_hunter_snipershot") },
            { 4, new Trait("Altruistic", "inv_misc_gift_02", "Selfish", "inv_misc_coin_02") },
            { 5, new Trait("Truthful", "inv_misc_toy_07", "Deceitful", "ability_rogue_disguise") },
            { 6, new Trait("Gentle", "inv_valentinescandysack", "Brutal", "ability_warrior_trauma") },
            { 7, new Trait("Superstitious", "spell_holy_holyguidance", "Rational", "inv_gizmo_02") },
            { 8, new Trait("Renegade", "ability_rogue_honoramongstthieves", "Paragon", "inv_misc_groupneedmore") },
            { 9, new Trait("Cautious", "spell_shadow_brainwash", "Impulsive", "achievement_bg_captureflag_eos") },
            { 10, new Trait("Ascetic", "inv_misc_food_pinenut", "Bon vivant", "inv_misc_food_99") },
            { 11, new Trait("Valorous", "ability_paladin_beaconoflight", "Spineless", "ability_druid_cower") },
        };

        public static readonly string[][] CharFields = {
            new[] { "FN", "First name" }, new[] { "LN", "Last name" }, new[] { "TI", "Short title" }, new[] { "FT", "Full title" },
            new[] { "RA", "Race" }, new[] { "CL", "Class" }, new[] { "AG", "Age" }, new[] { "BP", "Birthplace" },
            new[] { "RE", "Residence" }, new[] { "EC", "Eye color (text)" }, new[] { "HE", "Height" }, new[] { "WE", "Weight / build" },
        };

        public const string Break = "{img:Interface\\QUESTFRAME\\UI-HorizontalBreak:256:32}";

        public static Trait TraitOf(LNode e)
        {
            var id = e.GetNum("ID");
            if (id != null)
            {
                Trait t;
                return Builtin.TryGetValue((int)id.Value, out t) ? t : new Trait("?", "", "?", "");
            }
            return new Trait(e.GetStr("LT") ?? "", e.GetStr("LI") ?? "", e.GetStr("RT") ?? "", e.GetStr("RI") ?? "");
        }

        public static string StripNick(string fn) { return Regex.Replace(fn ?? "", " ?[\u201C\"][^\u201D\"]*[\u201D\"]", "").Trim(); }
        public static string FullName(Profile p) { return (StripNick(p.CharStr("FN")) + " " + (p.CharStr("LN") ?? "")).Trim(); }

        public static readonly string[][] T3Sections = { new[] { "PH", "Appearance" }, new[] { "PS", "Personality" }, new[] { "HI", "History" } };

        public sealed class AboutPart { public string Label, Text, Icon; }

        /// <summary>The About texts of the template the profile shows in game (TE).</summary>
        public static List<AboutPart> AboutParts(Profile p)
        {
            var o = new List<AboutPart>();
            var ab = p.Node("about");
            if (ab == null) return o;
            var te = (int)(ab.GetNum("TE") ?? 1);
            if (te == 2)
            {
                var t2 = ab.Get("T2");
                if (t2 != null)
                {
                    int i = 0;
                    foreach (var it in t2.ArrayItems().Where(x => x.Val.IsTable))
                        o.Add(new AboutPart { Label = "About block " + (++i), Text = it.Val.GetStr("TX") ?? "", Icon = it.Val.GetStr("IC") });
                }
            }
            else if (te == 3)
            {
                var t3 = ab.Get("T3");
                foreach (var s in T3Sections)
                {
                    var sec = t3 == null ? null : t3.Get(s[0]);
                    o.Add(new AboutPart { Label = "About " + s[1], Text = sec == null ? "" : (sec.GetStr("TX") ?? ""), Icon = sec == null ? null : sec.GetStr("IC") });
                }
            }
            else
            {
                var t1 = ab.Get("T1");
                o.Add(new AboutPart { Label = "About", Text = t1 == null ? "" : (t1.GetStr("TX") ?? "") });
            }
            return o;
        }

        /// <summary>TRP3's tiled backgrounds (index → texture), read from the installed addon (Core\UITools.lua).</summary>
        public static List<KeyValuePair<int, string>> LoadBackgrounds(string root, string flavorDir)
        {
            var rel = Wow.AddonDir.Concat(new[] { "Core", "UITools.lua" }).ToArray();
            var cands = new List<string>();
            if (flavorDir != null) cands.Add(Fs.Find(flavorDir, true, rel));
            try { if (root != null) cands.AddRange(System.IO.Directory.GetDirectories(root, "_*_").Select(d => Fs.Find(d, true, rel))); } catch { }
            foreach (var f in cands)
            {
                try
                {
                    if (f == null || !System.IO.File.Exists(f)) continue;
                    var list = new List<KeyValuePair<int, string>>();
                    foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(f), "\\[(\\d+)\\]\\s*=\\s*\\{\\s*bgFile\\s*=\\s*\"([^\"]+)\""))
                        list.Add(new KeyValuePair<int, string>(int.Parse(m.Groups[1].Value), m.Groups[2].Value.Replace("\\\\", "\\")));
                    if (list.Count > 0) return list.OrderBy(x => x.Key).ToList();
                }
                catch { }
            }
            return null;
        }

        public static string BackgroundName(int index, string path)
        {
            if (path == null) return index + ". Background " + index;
            var parts = path.Split('\\');
            var file = parts[parts.Length - 1];
            var folder = parts.Length > 1 ? parts[parts.Length - 2] : "";
            return index + ". " + file + (folder != "" ? "  (" + folder + ")" : "");
        }
    }

    public static class Checker
    {
        static List<LNode> Arr(LNode parent, string key)
        {
            var n = parent == null ? null : parent.Get(key);
            return n == null ? new List<LNode>() : n.ArrayItems().Select(i => i.Val).Where(v => v.IsTable).ToList();
        }

        public static List<Check> Run(Profile p, IconList icons)
        {
            var o = new List<Check>();
            Action<string, string> add = (lv, m) => o.Add(new Check(lv, m));
            foreach (var b in p.Blocks.Values)
                if (b.Err != "") add("err", "The " + b.Key + " block cannot be edited: " + b.Err);
            Action<string, string> icon = (x, where) =>
            {
                if (icons != null && !string.IsNullOrEmpty(x) && !icons.Exists(x)) add("err", "Icon not found in this game's icon list: \"" + x + "\" (" + where + ").");
            };

            if (p.Kind == "account") return o;
            if (p.Comp)
            {
                var d = p.Node("data");
                if (d != null)
                {
                    icon(d.GetStr("IC"), "profile icon");
                    if (string.IsNullOrWhiteSpace(d.GetStr("NA"))) add("warn", "The companion has no name (NA): Total RP 3 shows the profile name instead.");
                    var nh = d.GetStr("NH");
                    if (!string.IsNullOrEmpty(nh) && !Regex.IsMatch(nh, "^[0-9a-fA-F]{6}$")) add("warn", "Name color is not a valid hex color: \"" + nh + "\".");
                    Markup(d.GetStr("TX") ?? "", "Description", add, icon);
                }
                var cpe = p.Node("PE");
                if (cpe != null)
                    foreach (var it in cpe.KeyedItems().Where(i => i.Val.IsTable))
                    {
                        icon(it.Val.GetStr("IC"), "glance " + it.Key);
                        if (it.Val.GetBool("AC") == true && string.IsNullOrWhiteSpace(it.Val.GetStr("TI"))) add("warn", "Glance " + it.Key + " is active but has no title.");
                    }
                if (!p.IsNew && (p.Links == null || p.Links.KeyedItems().Count == 0)) add("info", "No companion is linked to this profile yet: link one in the Links tab or in game.");
                if (p.Links != null)
                    foreach (var it in p.Links.KeyedItems())
                    {
                        var id = Convert.ToString(it.Key, System.Globalization.CultureInfo.InvariantCulture);
                        var ty = it.Val.Kind == LKind.Str ? it.Val.S : it.Val.Raw;
                        if (ty != "MOUNT" && ty != "BATTLE_PET" && ty != "PET") add("warn", "Link \"" + id + "\" has an unknown type (" + ty + ").");
                        else if (ty == "MOUNT" && !Regex.IsMatch(id, "^[0-9]+$")) add("err", "Mount link \"" + id + "\" is not a spell number: it does nothing in game.");
                    }
                return o;
            }
            var cn = p.Chars;
            if (cn != null)
            {
                icon(cn.GetStr("IC"), "profile icon");
                if (string.IsNullOrWhiteSpace(cn.GetStr("FN")) && !p.IsDefault) add("warn", "The first name (FN) is empty.");
                foreach (var k in new[] { "EH", "CH" })
                {
                    var v = cn.GetStr(k);
                    if (!string.IsNullOrEmpty(v) && !Regex.IsMatch(v, "^[0-9a-fA-F]{6}$")) add("warn", (k == "EH" ? "Eye color" : "Name color") + " is not a valid hex color: \"" + v + "\".");
                }
                var seen = new HashSet<string>();
                foreach (var e in Arr(cn, "PS"))
                {
                    var t = Trp.TraitOf(e);
                    if (!seen.Add((t.Left + "/" + t.Right).ToLowerInvariant())) add("warn", "Duplicate trait: " + t.Left + " / " + t.Right + ".");
                    if (e.GetNum("ID") == null)
                    {
                        if (string.IsNullOrWhiteSpace(t.Left) || string.IsNullOrWhiteSpace(t.Right)) add("warn", "A custom trait has an empty name.");
                        icon(e.GetStr("LI"), "trait " + t.Left); icon(e.GetStr("RI"), "trait " + t.Right);
                    }
                    var v2 = e.GetNum("V2");
                    if (v2 != null && (v2 < 0 || v2 > 20)) add("warn", "Trait " + t.Left + " / " + t.Right + ": value out of range (" + v2 + ").");
                }
                foreach (var e in Arr(cn, "MI"))
                {
                    icon(e.GetStr("IC"), "additional information " + (e.GetStr("NA") ?? ""));
                    if (string.IsNullOrWhiteSpace(e.GetStr("NA"))) add("warn", "An additional information entry has no name.");
                }
            }
            var mc = p.Node("misc");
            if (mc != null)
            {
                var pe = mc.Get("PE");
                if (pe != null)
                    foreach (var it in pe.KeyedItems().Where(i => i.Val.IsTable))
                    {
                        icon(it.Val.GetStr("IC"), "glance " + it.Key);
                        if (it.Val.GetBool("AC") == true && string.IsNullOrWhiteSpace(it.Val.GetStr("TI"))) add("warn", "Glance " + it.Key + " is active but has no title.");
                    }
            }
            var ab = p.Node("about");
            var parts = Trp.AboutParts(p);
            if (ab != null && !p.IsDefault && parts.All(x => string.IsNullOrWhiteSpace(x.Text)) && parts.Count > 0)
                add("warn", "The About page is empty for the selected template (" + Lua.FormatNum(ab.GetNum("TE") ?? 1) + "): nothing is shown in game.");
            foreach (var part in parts)
            {
                icon(part.Icon, part.Label);
                Markup(part.Text, part.Label, add, icon);
            }
            if (p.IsDefault || p.Name == "Default profile")
                add("info", "This is TRP3's default profile: the addon rewrites its name, race, class and icon at every login.");
            return o;
        }

        /// <summary>Checks on TRP3 markup: icons, unbalanced tags, colors, links.</summary>
        static void Markup(string tx, string L, Action<string, string> add, Action<string, string> icon)
        {
            {
                foreach (Match m in Regex.Matches(tx, "\\{icon:([^:}]+):\\d+\\}")) icon(m.Groups[1].Value, L);
                foreach (var tag in new[] { "h1", "h2", "h3", "p" })
                {
                    int open = Regex.Matches(tx, "\\{" + tag + "(?::[lcr])?\\}").Count, close = Regex.Matches(tx, "\\{/" + tag + "\\}").Count;
                    if (open != close) add("warn", L + ": " + open + " {" + tag + "} tags opened but " + close + " closed.");
                }
                int co = Regex.Matches(tx, "\\{col:[^}]*\\}").Count, cc = Regex.Matches(tx, "\\{/col\\}").Count;
                if (co != cc) add("warn", L + ": " + co + " {col} tags opened but " + cc + " closed.");
                foreach (Match m in Regex.Matches(tx, "\\{col:([^}]*)\\}"))
                    if (!Regex.IsMatch(m.Groups[1].Value, "^[0-9a-fA-F]{6}$")) add("warn", L + ": invalid color in " + m.Value + ".");
                foreach (Match m in Regex.Matches(tx, "\\{link\\*([^*}]*)\\*"))
                    if (!Regex.IsMatch(m.Groups[1].Value, "^https?://", RegexOptions.IgnoreCase)) add("warn", L + ": link without http(s):// — " + m.Groups[1].Value);
            }
        }
    }
}

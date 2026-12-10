// Visual themes: three palettes, the fonts and the control styles shared by every window.
// Brushes are single mutable instances: switching theme changes their colours in place,
// so everything already on screen follows without being rebuilt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace Trp3Editor
{
    public sealed class ThemeDef
    {
        public string Key, Name;     // Key = family ("leather", "class-mage"); each family has a light and a dark version
        public bool Dark;
        public string Group = "";   // "" = the three main themes, "class" = WoW class colours
        public Dictionary<string, Color> C = new Dictionary<string, Color>();
    }

    public static class Theme
    {
        // every colour role; each becomes an application resource with the same name
        static readonly string[] Roles = {
            "Bg", "Panel", "Card", "CardLine", "Line", "Text", "Muted", "Accent", "Input", "InputLine",
            "Sel", "Hover", "Pri", "PriText", "Btn", "BtnText", "Scroll", "Link",
            "Err", "Warn", "Info", "Ok", "Changed", "BannerErr", "BannerWarn", "DiffDel", "DiffAdd", "CodeBg",
        };

        static readonly string[][] Classes = {
            new[] { "death-knight", "Death Knight", "C41E3A" }, new[] { "demon-hunter", "Demon Hunter", "A330C9" },
            new[] { "druid", "Druid", "FF7C0A" }, new[] { "evoker", "Evoker", "33937F" }, new[] { "hunter", "Hunter", "AAD372" },
            new[] { "mage", "Mage", "3FC7EB" }, new[] { "monk", "Monk", "00FF98" }, new[] { "paladin", "Paladin", "F48CBA" },
            new[] { "priest", "Priest", "FFFFFF" }, new[] { "rogue", "Rogue", "FFF468" }, new[] { "shaman", "Shaman", "0070DD" },
            new[] { "warlock", "Warlock", "8788EE" }, new[] { "warrior", "Warrior", "C69B6D" },
        };

        public static readonly ThemeDef[] All = BuildAll();
        public const string DefaultKey = "leather";

        static ThemeDef[] BuildAll()
        {
            var l = new List<ThemeDef> {
                Def("parchment", "Parchment", false,
                    "Bg EFE4CC", "Panel F6EEDB", "Card FAF4E6", "CardLine D3BF94", "Line B89B6A", "Text 3B2A1A", "Muted 76604A",
                    "Accent 8A5A1E", "Input FFFBF2", "InputLine B9A27A", "Sel E3D0A6", "Hover EBDDBE", "Pri 7A2E22", "PriText FBF6EA",
                    "Btn F3E8D0", "BtnText 3B2A1A", "Scroll C9B48A", "Link 2F5E8C",
                    "Err A3261B", "Warn 9A5A06", "Info 2F5E8C", "Ok 3F7030", "Changed C26A0A",
                    "BannerErr F4D3C8", "BannerWarn F3E2B5", "DiffDel EFC7BC", "DiffAdd D3E4BC", "CodeBg F3EAD6"),
                Def("parchment", "Parchment", true,
                    "Bg 201913", "Panel 28201A", "Card 30271F", "CardLine 4E3F2C", "Line 66523A", "Text EFE3CC", "Muted AE9C80",
                    "Accent E0A56A", "Input 17120E", "InputLine 66523A", "Sel 4A3624", "Hover 382A1F", "Pri A8402F", "PriText FBF0E0",
                    "Btn 33291F", "BtnText EFE3CC", "Scroll 66523A", "Link 9CC3EA",
                    "Err F08A78", "Warn F2D15C", "Info 8DB6E8", "Ok 9CCB8A", "Changed F2D15C",
                    "BannerErr 4E2620", "BannerWarn 4A3E1C", "DiffDel 5C2C24", "DiffAdd 30482A", "CodeBg 17120E"),
                Def("leather", "Leather and gold", false,
                    "Bg F2EDE4", "Panel FAF7F1", "Card FFFDF9", "CardLine DDD0B8", "Line C4AE86", "Text 2B2116", "Muted 6E5E48",
                    "Accent 8A6514", "Input FFFFFF", "InputLine C4AE86", "Sel EADCBC", "Hover F2E8D2", "Pri B8912F", "PriText 1B1612",
                    "Btn F3ECDD", "BtnText 2B2116", "Scroll CDBB97", "Link 1F5FA8",
                    "Err A3261B", "Warn 9A5A06", "Info 2F5E8C", "Ok 3F7030", "Changed C26A0A",
                    "BannerErr F6DAD2", "BannerWarn F5E7C2", "DiffDel F2CFC6", "DiffAdd D8E9C8", "CodeBg F6F1E7"),
                Def("leather", "Leather and gold", true,
                    "Bg 1B1612", "Panel 231C16", "Card 2A221B", "CardLine 4A3B26", "Line 5C4A2E", "Text ECE2CC", "Muted A89878",
                    "Accent D4AF5A", "Input 14100D", "InputLine 5C4A2E", "Sel 3E3020", "Hover 30261B", "Pri C9A24C", "PriText 1B1612",
                    "Btn 2E251C", "BtnText ECE2CC", "Scroll 5C4A2E", "Link 8FBFEA",
                    "Err EF7D6A", "Warn F0A050", "Info 8DB6E8", "Ok 8CC084", "Changed F0A050",
                    "BannerErr 4A2420", "BannerWarn 45351A", "DiffDel 5A2A24", "DiffAdd 2E4A28", "CodeBg 14100D"),
                Def("arcane", "Arcane", false,
                    "Bg ECEEF8", "Panel F5F6FC", "Card FFFFFF", "CardLine D3D8EE", "Line B3BBE0", "Text 1C2240", "Muted 5A6390",
                    "Accent 5646C8", "Input FFFFFF", "InputLine B3BBE0", "Sel DCD8FA", "Hover E8E6FC", "Pri 6C5CE7", "PriText FFFFFF",
                    "Btn EEF0FA", "BtnText 1C2240", "Scroll C2C8E6", "Link 1F5FA8",
                    "Err B3263E", "Warn 9A5A06", "Info 2F5E8C", "Ok 2E7050", "Changed C26A0A",
                    "BannerErr F7DCE2", "BannerWarn F5E7C8", "DiffDel F4CDD8", "DiffAdd CFEBDD", "CodeBg F2F3FA"),
                Def("arcane", "Arcane", true,
                    "Bg 12162A", "Panel 181E36", "Card 1D2440", "CardLine 333D66", "Line 38426C", "Text DDE3F5", "Muted 8D97BF",
                    "Accent B4A8FF", "Input 0E1222", "InputLine 3F4A78", "Sel 2A3260", "Hover 222A4C", "Pri 8C7BFF", "PriText 12162A",
                    "Btn 232B4D", "BtnText DDE3F5", "Scroll 3F4A78", "Link 8FD0FF",
                    "Err F28B9E", "Warn F2B56B", "Info 7FC4F5", "Ok 7DD3A8", "Changed F2B56B",
                    "BannerErr 4A1F33", "BannerWarn 40361F", "DiffDel 5A2440", "DiffAdd 1F4A3C", "CodeBg 0E1222"),
            };
            // one theme per class in both versions, built from the official class colour
            foreach (var c in Classes) { l.Add(ClassTheme(c[0], c[1], c[2], false)); l.Add(ClassTheme(c[0], c[1], c[2], true)); }
            return l.ToArray();
        }

        // ------------------------------------------------------------------ class themes
        static Color Hex(string h) { return (Color)ColorConverter.ConvertFromString("#" + h); }
        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        }
        public static double Lum(Color c)
        {
            Func<byte, double> ch = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B);
        }
        /// <summary>WCAG contrast ratio (1 to 21).</summary>
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        static double Hue(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
            if (d < 0.08) return -1;   // grey: no hue
            double h = mx == r ? ((g - b) / d) % 6 : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
            return (h * 60 + 360) % 360;
        }
        static bool NearHue(Color a, double hue, double within) { var h = Hue(a); if (h < 0) return false; var dd = Math.Abs(h - hue) % 360; return Math.Min(dd, 360 - dd) <= within; }
        /// <summary>Lightens (on dark backgrounds) or darkens (on light ones) a colour until it reaches the wanted contrast.</summary>
        static Color Readable(Color c, Color bg, double ratio)
        {
            var toward = Lum(bg) > 0.35 ? Colors.Black : Colors.White;
            for (int i = 0; i <= 25 && Contrast(c, bg) < ratio; i++) c = Mix(c, toward, 0.08);
            return c;
        }

        static ThemeDef ClassTheme(string key, string name, string hex, bool dark)
        {
            var cc = Hex(hex);
            bool grey = Hue(cc) < 0;                      // priest: white has no hue
            var d = new ThemeDef { Key = "class-" + key, Name = name, Dark = dark, Group = "class" };
            var C = d.C;
            if (dark)
            {
                Func<double, Color> tint = x => Mix(Hex("101012"), cc, grey ? x * 0.6 : x);
                C["Bg"] = tint(0.05); C["Panel"] = tint(0.08); C["Card"] = tint(0.11); C["Input"] = Mix(Hex("0A0A0B"), cc, grey ? 0.02 : 0.04);
                C["Btn"] = tint(0.15); C["Hover"] = tint(0.19); C["Sel"] = tint(0.30);
                C["CardLine"] = Mix(Hex("2A2A2C"), cc, grey ? 0.15 : 0.28); C["Line"] = Mix(Hex("333336"), cc, grey ? 0.25 : 0.42);
                // a white accent needs the body text a little dimmer, or titles and selection would not stand out
                C["Text"] = grey ? Hex("CDCDD3") : Mix(Hex("EEEEEE"), cc, 0.06);
                C["Muted"] = Mix(Hex("9A9AA0"), cc, grey ? 0.1 : 0.22);
                C["Accent"] = Readable(cc, C["Card"], 4.5);
                C["Pri"] = cc;
                C["Link"] = NearHue(cc, 205, 30) ? Hex("B8E0FF") : Hex("8FBFEA");
                C["Info"] = Hex("8DB6E8"); C["Ok"] = Hex("8CC084");
                C["Err"] = NearHue(cc, 350, 25) ? Hex("FF9A7A") : Hex("EF7D6A");
                // "changed" and "check" are orange: on orange classes they turn to gold so they never look like the accent
                C["Warn"] = NearHue(cc, 30, 22) ? Hex("F2D15C") : Hex("F0A050");
                C["Changed"] = C["Warn"];
                C["BannerErr"] = Mix(C["Bg"], C["Err"], 0.22); C["BannerWarn"] = Mix(C["Bg"], C["Warn"], 0.18);
                C["DiffDel"] = Mix(C["Bg"], Hex("E0605A"), 0.30); C["DiffAdd"] = Mix(C["Bg"], Hex("6FBF6A"), 0.28);
                C["CodeBg"] = C["Input"];
            }
            else
            {
                // white cannot tint a light page: the priest's light version uses silver instead
                var src = grey ? Hex("9AA0AC") : cc;
                Func<double, Color> tint = x => Mix(Hex("F6F6F8"), src, x);
                C["Bg"] = tint(0.08); C["Panel"] = tint(0.035); C["Card"] = Mix(Colors.White, src, 0.02); C["Input"] = Colors.White;
                C["Btn"] = tint(0.12); C["Hover"] = tint(0.16); C["Sel"] = tint(0.27);
                C["CardLine"] = Mix(Hex("D9D9DD"), src, 0.25); C["Line"] = Mix(Hex("BDBDC3"), src, 0.40);
                C["Text"] = Mix(Hex("18181C"), src, 0.08);
                C["Muted"] = Readable(Mix(Hex("5C5C64"), src, 0.2), C["Bg"], 4.6);
                // the accent must read on every light surface: the selected tab uses Hover, the darkest one
                C["Accent"] = Readable(src, C["Hover"], 4.6);
                // pale class colours (monk, rogue, hunter, priest) are darkened so the Save button stands out from the page
                C["Pri"] = Contrast(src, C["Bg"]) >= 1.8 ? src : Readable(src, C["Bg"], 2.4);
                C["Link"] = NearHue(cc, 205, 30) ? Hex("0B4F8A") : Hex("1F5FA8");
                C["Info"] = Hex("2F5E8C"); C["Ok"] = Hex("3F7030");
                C["Err"] = NearHue(cc, 350, 25) ? Hex("B8461C") : Hex("B3261E");
                bool orange = NearHue(cc, 30, 22);
                C["Warn"] = orange ? Hex("7A6400") : Hex("9A5A06");
                C["Changed"] = orange ? Hex("A08400") : Hex("C26A0A");
                C["BannerErr"] = Mix(Colors.White, C["Err"], 0.14); C["BannerWarn"] = Mix(Colors.White, C["Warn"], 0.16);
                C["DiffDel"] = Mix(Colors.White, Hex("E0605A"), 0.30); C["DiffAdd"] = Mix(Colors.White, Hex("6FBF6A"), 0.30);
                C["CodeBg"] = C["Panel"];
            }
            C["InputLine"] = C["Line"]; C["Scroll"] = C["Line"]; C["BtnText"] = C["Text"];
            C["PriText"] = Contrast(C["Pri"], Hex("111111")) >= Contrast(C["Pri"], Colors.White) ? Hex("111111") : Colors.White;
            return d;
        }

        /// <summary>Contrast of the pairs that matter, for every theme (used by the tests).</summary>
        public static string ContrastReport()
        {
            var pairs = new[] { "Text/Bg", "Text/Card", "Text/Input", "Muted/Card", "Accent/Card", "Accent/Panel", "PriText/Pri", "BtnText/Btn",
                "Err/Card", "Warn/Card", "Ok/Card", "Info/Card", "Link/Card", "Changed/Input", "Text/BannerErr", "Text/BannerWarn", "Text/Sel" };
            var sb = new System.Text.StringBuilder();
            foreach (var th in All)
            {
                var low = new List<string>(); double min = 99;
                foreach (var pr in pairs)
                {
                    var ab = pr.Split('/'); var r = Contrast(th.C[ab[0]], th.C[ab[1]]);
                    min = Math.Min(min, r);
                    double need = ab[0] == "Changed" ? 3 : 4.5;   // a border only needs 3:1
                    if (r < need) low.Add(pr + " " + r.ToString("0.0"));
                }
                sb.AppendLine((th.Key + (th.Dark ? " dark" : " light")).PadRight(26) + " min " + min.ToString("0.0") + (low.Count > 0 ? "   LOW: " + string.Join(", ", low) : "   ok"));
            }
            return sb.ToString();
        }

        static ThemeDef Def(string key, string name, bool dark, params string[] pairs)
        {
            var d = new ThemeDef { Key = key, Name = name, Dark = dark };
            foreach (var p in pairs)
            {
                var kv = p.Split(' ');
                d.C[kv[0]] = (Color)ColorConverter.ConvertFromString("#" + kv[1]);
            }
            return d;
        }

        static readonly Dictionary<string, SolidColorBrush> brushes = Roles.ToDictionary(r => r, r => new SolidColorBrush(Colors.Gray));
        public static SolidColorBrush B(string role) { return brushes[role]; }

        public static readonly SolidColorBrush Bg = B("Bg"), Panel = B("Panel"), Card = B("Card"), CardLine = B("CardLine"), Line = B("Line"),
            Text = B("Text"), Muted = B("Muted"), Accent = B("Accent"), Input = B("Input"), InputLine = B("InputLine"),
            Err = B("Err"), Warn = B("Warn"), Info = B("Info"), Ok = B("Ok"), Changed = B("Changed"),
            BannerErr = B("BannerErr"), BannerWarn = B("BannerWarn"), DiffDel = B("DiffDel"), DiffAdd = B("DiffAdd"), CodeBg = B("CodeBg"),
            Sel = B("Sel");

        public static ThemeDef Current { get; private set; }
        public static FontFamily Head, Body;
        public static bool FontsEmbedded;
        public const double BodySize = 14.5;
        public static event Action Changed_;

        /// <summary>The theme families in menu order (one entry per family).</summary>
        public static IEnumerable<ThemeDef> Families { get { return All.Where(t => t.Dark); } }

        /// <summary>A family's version; mode "light"/"dark", or empty for the family's usual one (parchment light, the others dark).</summary>
        public static ThemeDef Find(string key, string mode)
        {
            if (!All.Any(t => t.Key == key)) key = DefaultKey;
            bool dark = mode == "light" ? false : mode == "dark" ? true : key != "parchment";
            return All.First(t => t.Key == key && t.Dark == dark);
        }

        /// <summary>Once at start-up: fonts, styles, window hooks.</summary>
        public static void Init(Application app, string key, string mode)
        {
            LoadFonts();
            var res = app.Resources;
            res["HeadFont"] = Head;
            res["BodyFont"] = Body;
            res.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(StylesXaml));
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => { if (e.OriginalSource is Window) Caption((Window)s); }));
            Apply(key, mode);
        }

        public static void Apply(string key, string mode)
        {
            Current = Find(key, mode);
            // code-built elements share the mutable brushes; styles read application resources,
            // which WPF freezes, so they get fresh frozen copies
            var res = Application.Current != null ? Application.Current.Resources : null;
            foreach (var r in Roles)
            {
                brushes[r].Color = Current.C[r];
                if (res != null) { var fb = new SolidColorBrush(Current.C[r]); fb.Freeze(); res[r] = fb; }
            }
            if (Application.Current != null) foreach (Window w in Application.Current.Windows) Caption(w);
            if (Changed_ != null) Changed_();
        }

        // ------------------------------------------------------------------ fonts
        // Cinzel and EB Garamond (SIL Open Font License) are embedded in the exe when the build finds them
        // in the fonts folder; they are written next to the settings and loaded from there.
        static void LoadFonts()
        {
            Head = new FontFamily("Palatino Linotype, Book Antiqua, Georgia");
            Body = new FontFamily("Palatino Linotype, Book Antiqua, Georgia");
            try
            {
                var asm = typeof(Theme).Assembly;
                var names = asm.GetManifestResourceNames().Where(n => n.StartsWith("font.") && n.EndsWith(".ttf")).ToList();
                if (names.Count == 0) return;
                var dir = Path.Combine(Settings.BaseDir, "fonts");
                Directory.CreateDirectory(dir);
                foreach (var n in names)
                {
                    var f = Path.Combine(dir, n.Substring(5));
                    using (var s = asm.GetManifestResourceStream(n))
                    {
                        if (File.Exists(f) && new FileInfo(f).Length == s.Length) continue;
                        using (var o = File.Create(f)) s.CopyTo(o);
                    }
                }
                var uri = new Uri(dir.TrimEnd('\\') + "\\");
                bool head = names.Any(n => n.Contains("Cinzel")), body = names.Any(n => n.Contains("Garamond"));
                if (head) Head = new FontFamily(uri, "./#Cinzel, Palatino Linotype, Georgia");
                if (body) Body = new FontFamily(uri, "./#EB Garamond, Palatino Linotype, Georgia");
                FontsEmbedded = head && body;
            }
            catch { }
        }

        // ------------------------------------------------------------------ title bar colours (Windows 10 2004+ / 11)
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        static void Caption(Window w)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero || Current == null) return;
                int dark = Current.Dark ? 1 : 0;
                DwmSetWindowAttribute(h, 20, ref dark, 4);
                Func<Color, int> rgb = c => c.R | (c.G << 8) | (c.B << 16);
                int cap = rgb(Current.C["Panel"]), txt = rgb(Current.C["Text"]), border = rgb(Current.C["Line"]);
                DwmSetWindowAttribute(h, 35, ref cap, 4);
                DwmSetWindowAttribute(h, 36, ref txt, 4);
                DwmSetWindowAttribute(h, 34, ref border, 4);
            }
            catch { }
        }

        // ------------------------------------------------------------------ control styles
        const string StylesXaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <Style TargetType='Window'>
    <Setter Property='Background' Value='{DynamicResource Bg}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FontFamily' Value='{DynamicResource BodyFont}'/>
    <Setter Property='FontSize' Value='14.5'/>
  </Style>

  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='{DynamicResource Panel}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource Line}'/>
    <Setter Property='FontFamily' Value='{DynamicResource BodyFont}'/>
    <Setter Property='FontSize' Value='13.5'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToolTip'>
        <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='3' Padding='8,5'>
          <ContentPresenter/>
        </Border>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='Hyperlink'>
    <Setter Property='Foreground' Value='{DynamicResource Link}'/>
  </Style>

  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource BtnText}'/>
    <Setter Property='Background' Value='{DynamicResource Btn}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource Line}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Padding' Value='10,3'/>
    <Setter Property='SnapsToDevicePixels' Value='True'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='3' Padding='{TemplateBinding Padding}'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Sel}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Background' Value='{DynamicResource Pri}'/>
    <Setter Property='Foreground' Value='{DynamicResource PriText}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource Pri}'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
  </Style>

  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Background' Value='{DynamicResource Input}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource InputLine}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='CaretBrush' Value='{DynamicResource Text}'/>
    <Setter Property='SelectionBrush' Value='{DynamicResource Accent}'/>
    <Setter Property='Padding' Value='3,2'/>
    <Setter Property='SnapsToDevicePixels' Value='True'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='TextBox'>
        <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='2'>
          <ScrollViewer x:Name='PART_ContentHost' Focusable='False' HorizontalScrollBarVisibility='Hidden' VerticalScrollBarVisibility='Hidden'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.55'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <ControlTemplate x:Key='CbToggle' TargetType='ToggleButton'>
    <Border x:Name='b' Background='{DynamicResource Input}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='2'>
      <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,8,0' Data='M0,0 L4.5,5 L9,0 Z' Fill='{DynamicResource Accent}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate>

  <Style TargetType='ComboBox'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Background' Value='{DynamicResource Input}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource InputLine}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Padding' Value='6,3,24,3'/>
    <Setter Property='SnapsToDevicePixels' Value='True'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='ScrollViewer.CanContentScroll' Value='True'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ComboBox'>
        <Grid>
          <ToggleButton x:Name='tg' Template='{StaticResource CbToggle}' Focusable='False' ClickMode='Press'
                        BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'
                        IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'/>
          <ContentPresenter x:Name='cp' IsHitTestVisible='False' Margin='{TemplateBinding Padding}' VerticalAlignment='Center' HorizontalAlignment='Left'
                            Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                            ContentTemplateSelector='{TemplateBinding ItemTemplateSelector}' ContentStringFormat='{TemplateBinding SelectionBoxItemStringFormat}'/>
          <TextBox x:Name='PART_EditableTextBox' Visibility='Hidden' Margin='1,1,22,1' BorderThickness='0' Background='Transparent' VerticalAlignment='Center'
                   IsReadOnly='{Binding IsReadOnly, RelativeSource={RelativeSource TemplatedParent}}'/>
          <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'
                 IsOpen='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}}'>
            <Border MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}'
                    Background='{DynamicResource Panel}' BorderBrush='{DynamicResource Line}' BorderThickness='1' Margin='0,1,0,0'>
              <ScrollViewer SnapsToDevicePixels='True'>
                <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
              </ScrollViewer>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsEditable' Value='True'>
            <Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/>
            <Setter TargetName='cp' Property='Visibility' Value='Hidden'/>
          </Trigger>
          <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='tg' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Padding' Value='8,4'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ComboBoxItem'>
        <Border x:Name='b' Background='Transparent' BorderThickness='3,0,0,0' BorderBrush='Transparent' Padding='{TemplateBinding Padding}'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='b' Property='Background' Value='{DynamicResource Sel}'/>
            <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='TabControl'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='TabControl'>
        <Grid>
          <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='*'/></Grid.RowDefinitions>
          <Border BorderBrush='{DynamicResource Line}' BorderThickness='0,0,0,1'>
            <TabPanel x:Name='HeaderPanel' IsItemsHost='True' KeyboardNavigation.TabIndex='1' Margin='2,0,2,-1'/>
          </Border>
          <ContentPresenter Grid.Row='1' x:Name='PART_SelectedContentHost' ContentSource='SelectedContent' Margin='0,8,0,0'/>
        </Grid>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='TabItem'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='TabItem'>
        <Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='0,0,0,2' Padding='{TemplateBinding Padding}' Margin='0,0,6,0'>
          <ContentPresenter x:Name='h' ContentSource='Header' RecognizesAccessKey='True' HorizontalAlignment='Center'
                            TextElement.FontFamily='{DynamicResource HeadFont}' TextElement.FontSize='13.5' TextElement.Foreground='{DynamicResource Muted}'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='TextElement.Foreground' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='h' Property='TextElement.Foreground' Value='{DynamicResource Accent}'/>
            <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/>
            <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='CheckBox'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='CheckBox'>
        <StackPanel Orientation='Horizontal' Background='Transparent'>
          <Border x:Name='box' Width='15' Height='15' Background='{DynamicResource Input}' BorderBrush='{DynamicResource InputLine}' BorderThickness='1' CornerRadius='2' VerticalAlignment='Center'>
            <Path x:Name='chk' Visibility='Hidden' Data='M2,7 L6,11 L13,3' Stroke='{DynamicResource Accent}' StrokeThickness='2' Margin='-1,-1,0,0'/>
          </Border>
          <ContentPresenter Margin='6,0,0,0' VerticalAlignment='Center'/>
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='chk' Property='Visibility' Value='Visible'/></Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='ContextMenu'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FontFamily' Value='{DynamicResource BodyFont}'/>
    <Setter Property='FontSize' Value='14.5'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ContextMenu'>
        <Border Background='{DynamicResource Panel}' BorderBrush='{DynamicResource Line}' BorderThickness='1' Padding='2'>
          <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
        </Border>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='MenuItem'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='MenuItem'>
        <Border x:Name='b' Background='Transparent' Padding='8,5,16,5'>
          <Grid>
            <Grid.ColumnDefinitions><ColumnDefinition Width='20'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
            <TextBlock x:Name='chk' Text='&#x2713;' Foreground='{DynamicResource Accent}' Visibility='Hidden' VerticalAlignment='Center'/>
            <ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='chk' Property='Visibility' Value='Visible'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='{DynamicResource Muted}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style x:Key='SbPage' TargetType='RepeatButton'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='IsTabStop' Value='False'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key='SbThumb' TargetType='Thumb'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Thumb'>
        <Border x:Name='t' Background='{DynamicResource Scroll}' CornerRadius='4' Margin='3'/>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsDragging' Value='True'><Setter TargetName='t' Property='Background' Value='{DynamicResource Accent}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='13'/>
    <Setter Property='MinWidth' Value='13'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Border Background='Transparent'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource SbPage}' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
            <Track.Thumb><Thumb Style='{StaticResource SbThumb}'/></Track.Thumb>
            <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource SbPage}' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
          </Track>
        </Border>
      </ControlTemplate>
    </Setter.Value></Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Width' Value='Auto'/>
        <Setter Property='MinWidth' Value='0'/>
        <Setter Property='Height' Value='13'/>
        <Setter Property='MinHeight' Value='13'/>
        <Setter Property='Template'><Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Border Background='Transparent'>
              <Track x:Name='PART_Track' IsDirectionReversed='False'>
                <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource SbPage}' Command='ScrollBar.PageLeftCommand'/></Track.DecreaseRepeatButton>
                <Track.Thumb><Thumb Style='{StaticResource SbThumb}'/></Track.Thumb>
                <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource SbPage}' Command='ScrollBar.PageRightCommand'/></Track.IncreaseRepeatButton>
              </Track>
            </Border>
          </ControlTemplate>
        </Setter.Value></Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style x:Key='SlThumb' TargetType='Thumb'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Thumb'>
        <Ellipse x:Name='e' Width='15' Height='15' Fill='{DynamicResource Accent}' Stroke='{DynamicResource Bg}' StrokeThickness='2'/>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='e' Property='Stroke' Value='{DynamicResource Text}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='Slider'>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Slider'>
        <Grid MinHeight='26'>
          <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
          <Border Height='4' CornerRadius='2' Background='{DynamicResource InputLine}' VerticalAlignment='Center' Margin='7,0'/>
          <Track x:Name='PART_Track'>
            <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource SbPage}' Command='Slider.DecreaseLarge'/></Track.DecreaseRepeatButton>
            <Track.Thumb><Thumb Style='{StaticResource SlThumb}'/></Track.Thumb>
            <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource SbPage}' Command='Slider.IncreaseLarge'/></Track.IncreaseRepeatButton>
          </Track>
          <TickBar Grid.Row='1' x:Name='ticks' Height='4' Margin='7,2,7,0' Fill='{DynamicResource Line}' Placement='Bottom' Visibility='Collapsed'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='TickPlacement' Value='BottomRight'><Setter TargetName='ticks' Property='Visibility' Value='Visible'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>

  <Style TargetType='Expander'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
  </Style>
</ResourceDictionary>";
    }
}

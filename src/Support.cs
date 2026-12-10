// Settings, icon image cache, About preview renderer and small UI helpers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Trp3Editor
{
    // ====================================================================== settings
    public sealed class Settings
    {
        public string WowRoot = "";
        public string Install = "";
        public Dictionary<string, string> LastProfile = new Dictionary<string, string>();
        public double Width = 1280, Height = 860;
        public string Theme = Trp3Editor.Theme.DefaultKey;
        public string ThemeMode = "";   // "light", "dark" or "" (the theme's usual one)

        public static string BaseDir;   // where settings.json and the icon cache live
        public static string FilePath;

        public static void InitPaths(string overrideFile)
        {
            if (!string.IsNullOrEmpty(overrideFile))
            {
                FilePath = Path.GetFullPath(overrideFile);
                BaseDir = Path.GetDirectoryName(FilePath);
                Directory.CreateDirectory(BaseDir);
                return;
            }
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            // portable: keep the data next to the exe when that folder is writable
            if (CanWrite(exeDir)) BaseDir = Path.Combine(exeDir, "TRP3 Editor data");
            else BaseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TRP3 Editor");
            Directory.CreateDirectory(BaseDir);
            FilePath = Path.Combine(BaseDir, "settings.json");
        }

        static bool CanWrite(string dir)
        {
            try
            {
                var t = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(t, "x");
                File.Delete(t);
                return true;
            }
            catch { return false; }
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath, Encoding.UTF8));
                object v;
                if (d.TryGetValue("wowRoot", out v) && v is string) s.WowRoot = (string)v;
                if (d.TryGetValue("install", out v) && v is string) s.Install = (string)v;
                if (d.TryGetValue("width", out v) && v != null && !(v is string)) s.Width = Convert.ToDouble(v);
                if (d.TryGetValue("height", out v) && v != null && !(v is string)) s.Height = Convert.ToDouble(v);
                if (d.TryGetValue("theme", out v) && v is string) s.Theme = (string)v;
                if (d.TryGetValue("themeMode", out v) && v is string) s.ThemeMode = (string)v;
                if (d.TryGetValue("lastProfile", out v) && v is Dictionary<string, object>)
                    foreach (var kv in (Dictionary<string, object>)v) s.LastProfile[kv.Key] = Convert.ToString(kv.Value);
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                var d = new Dictionary<string, object> {
                    { "wowRoot", WowRoot }, { "install", Install },
                    { "width", Math.Round(Width) }, { "height", Math.Round(Height) }, { "lastProfile", LastProfile }, { "theme", Theme }, { "themeMode", ThemeMode },
                };
                File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // ====================================================================== icon images (zamimg, cached on disk)
    public static class IconImages
    {
        static readonly Dictionary<string, BitmapSource> mem = new Dictionary<string, BitmapSource>();
        static readonly Dictionary<string, List<Action<BitmapSource>>> pending = new Dictionary<string, List<Action<BitmapSource>>>();
        static readonly HashSet<string> failed = new HashSet<string>();
        static readonly SemaphoreSlim gate = new SemaphoreSlim(6);
        static string dir;

        static string Dir
        {
            get
            {
                if (dir == null) { dir = Path.Combine(Settings.BaseDir, "icon-cache"); Directory.CreateDirectory(dir); }
                return dir;
            }
        }

        static BitmapSource FromFile(string f)
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.UriSource = new Uri(f);
            b.EndInit();
            b.Freeze();
            return b;
        }

        /// <summary>Calls back (on the UI thread) with the icon image, or null if it cannot be found.</summary>
        public static void Get(string name, Action<BitmapSource> cb)
        {
            if (string.IsNullOrEmpty(name) || !Regex.IsMatch(name, "^[A-Za-z0-9_\\-]+$")) { cb(null); return; }
            var key = name.ToLowerInvariant();
            BitmapSource bs;
            if (mem.TryGetValue(key, out bs)) { cb(bs); return; }
            if (failed.Contains(key)) { cb(null); return; }
            var file = Path.Combine(Dir, key + ".jpg");
            if (File.Exists(file))
            {
                try { bs = FromFile(file); mem[key] = bs; cb(bs); return; }
                catch { try { File.Delete(file); } catch { } }
            }
            List<Action<BitmapSource>> list;
            if (pending.TryGetValue(key, out list)) { list.Add(cb); return; }
            pending[key] = new List<Action<BitmapSource>> { cb };
            var disp = Application.Current.Dispatcher;
            Task.Run(() =>
            {
                BitmapSource result = null;
                gate.Wait();
                try
                {
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "TRP3-Editor";
                        var bytes = wc.DownloadData("https://wow.zamimg.com/images/wow/icons/large/" + key + ".jpg");
                        var tmp = file + ".tmp";
                        File.WriteAllBytes(tmp, bytes);
                        if (File.Exists(file)) File.Delete(file);
                        File.Move(tmp, file);
                        result = FromFile(file);
                    }
                }
                catch { }
                finally { gate.Release(); }
                disp.BeginInvoke(new Action(() =>
                {
                    if (result != null) mem[key] = result; else failed.Add(key);
                    List<Action<BitmapSource>> cbs;
                    if (pending.TryGetValue(key, out cbs)) { pending.Remove(key); foreach (var c in cbs) c(result); }
                }));
            });
        }
    }

    /// <summary>Square icon: the image, or a red placeholder when the icon is missing.</summary>
    public sealed class IconView : Border
    {
        readonly Image img = new Image();
        readonly TextBlock miss = new TextBlock { FontSize = 9, Foreground = Brushes.MistyRose, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1) };
        string current;
        public IconView(double size)
        {
            Width = Height = size;
            Background = new SolidColorBrush(Color.FromRgb(20, 20, 20));
            BorderBrush = Brushes.Black; BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(3);
            var g = new Grid(); g.Children.Add(img); g.Children.Add(miss);
            Child = g;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        }
        /// <param name="name">icon name (already resolved from a file ID)</param>
        /// <param name="known">false if the icon is not in the game's list</param>
        public void Set(string name, bool known)
        {
            current = name;
            img.Source = null;
            ToolTip = string.IsNullOrEmpty(name) ? "(no icon)" : name + (known ? "" : "\n(not in this game's icon list)");
            BorderBrush = known ? Brushes.Black : Brushes.Firebrick;
            miss.Text = known ? "" : "?";
            if (!known || string.IsNullOrEmpty(name)) return;
            var asked = name;
            IconImages.Get(name, bs =>
            {
                if (current != asked) return;
                img.Source = bs;
                if (bs == null) { miss.Text = "?"; BorderBrush = Brushes.DarkOrange; ToolTip = name + "\n(image could not be downloaded: check your connection)"; }
            });
        }
    }

    // ====================================================================== TRP3 markup preview
    public static class Preview
    {
        static readonly Regex Tok = new Regex(
            "\\{(h[1-3]|p)(?::([lcr]))?\\}|\\{/(h[1-3]|p)\\}|\\{col:([0-9a-fA-F]{6})\\}|\\{/col\\}|\\{icon:([^:}]+):(\\d+)\\}|\\{img:([^:}]+):(\\d+):(\\d+)\\}|\\{link\\*([^*}]*)\\*([^}]*)\\}",
            RegexOptions.Compiled);

        public static FlowDocument Render(string text, Func<string, bool> iconKnown)
        {
            var doc = new FlowDocument
            {
                FontFamily = new FontFamily("Georgia"),
                FontSize = 14,
                Foreground = Brushes.White,
                PagePadding = new Thickness(18, 14, 18, 14),
                Background = new LinearGradientBrush(Color.FromRgb(74, 72, 69), Color.FromRgb(42, 41, 39), 90),
            };
            text = (text ?? "").Replace("\r", "");
            Paragraph para = null;
            var colors = new Stack<Brush>();
            Func<Paragraph> P = () =>
            {
                if (para == null) { para = new Paragraph { Margin = new Thickness(0) }; doc.Blocks.Add(para); }
                return para;
            };
            Action<string> addText = s =>
            {
                if (s.Length == 0) return;
                var parts = s.Split('\n');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0) P().Inlines.Add(new LineBreak());
                    if (parts[i].Length > 0)
                    {
                        var r = new Run(parts[i]);
                        if (colors.Count > 0) r.Foreground = colors.Peek();
                        P().Inlines.Add(r);
                    }
                }
            };
            int pos = 0;
            foreach (Match m in Tok.Matches(text))
            {
                addText(text.Substring(pos, m.Index - pos));
                pos = m.Index + m.Length;
                if (m.Groups[1].Success)
                {
                    var tag = m.Groups[1].Value;
                    para = new Paragraph { Margin = new Thickness(0, tag == "p" ? 0 : 4, 0, tag == "p" ? 0 : 2) };
                    if (tag == "h1") para.FontSize = 24; else if (tag == "h2") para.FontSize = 19; else if (tag == "h3") para.FontSize = 16;
                    var a = m.Groups[2].Value;
                    para.TextAlignment = a == "c" ? TextAlignment.Center : a == "r" ? TextAlignment.Right : TextAlignment.Left;
                    doc.Blocks.Add(para);
                    SkipNewline(text, ref pos);
                }
                else if (m.Groups[3].Success)
                {
                    para = null;
                    SkipNewline(text, ref pos);
                }
                else if (m.Groups[4].Success)
                {
                    colors.Push(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + m.Groups[4].Value)));
                }
                else if (m.Value == "{/col}") { if (colors.Count > 0) colors.Pop(); }
                else if (m.Groups[5].Success)
                {
                    var name = m.Groups[5].Value;
                    int size; int.TryParse(m.Groups[6].Value, out size);
                    size = Math.Max(8, Math.Min(64, size == 0 ? 24 : size));
                    var iv = new IconView(size) { Margin = new Thickness(1, 0, 1, -3) };
                    iv.Set(name, iconKnown(name));
                    P().Inlines.Add(new InlineUIContainer(iv) { BaselineAlignment = BaselineAlignment.Center });
                }
                else if (m.Groups[7].Success)
                {
                    var path = m.Groups[7].Value;
                    if (Regex.IsMatch(path, "HorizontalBreak", RegexOptions.IgnoreCase))
                    {
                        var line = new Border
                        {
                            Height = 2, Width = 256, Margin = new Thickness(0, 14, 0, 14), HorizontalAlignment = HorizontalAlignment.Center,
                            Background = new LinearGradientBrush(new GradientStopCollection {
                                new GradientStop(Colors.Transparent, 0), new GradientStop(Color.FromRgb(182, 155, 92), 0.2),
                                new GradientStop(Color.FromRgb(243, 220, 154), 0.5), new GradientStop(Color.FromRgb(182, 155, 92), 0.8),
                                new GradientStop(Colors.Transparent, 1) }, 0),
                        };
                        doc.Blocks.Add(new BlockUIContainer(line) { Margin = new Thickness(0) });
                        para = null;
                        SkipNewline(text, ref pos);
                    }
                    else P().Inlines.Add(new Run("[image " + path + "]") { Foreground = Brushes.Silver, FontSize = 11 });
                }
                else if (m.Groups[10].Success)
                {
                    var url = m.Groups[10].Value; var label = m.Groups[11].Value;
                    if (Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase))
                    {
                        var h = new Hyperlink(new Run(label)) { Foreground = new SolidColorBrush(Color.FromRgb(127, 193, 255)), ToolTip = url };
                        h.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
                        P().Inlines.Add(h);
                    }
                    else addText(label);
                }
            }
            addText(text.Substring(pos));
            return doc;
        }

        static void SkipNewline(string text, ref int pos) { if (pos < text.Length && text[pos] == '\n') pos++; }
    }

    // ====================================================================== UI helpers
    public static class Ui
    {
        // all colours come from the current theme (see Theme.cs)
        public static readonly Brush Changed = Theme.Changed, Normal = Theme.InputLine, Muted = Theme.Muted, Accent = Theme.Accent,
            Err = Theme.Err, Warn = Theme.Warn, Info = Theme.Info, Ok = Theme.Ok, CardBg = Theme.Card, CardLine = Theme.CardLine;

        public static TextBlock T(string s, double size = 0, bool bold = false, Brush fg = null)
        {
            var t = new TextBlock { Text = s ?? "", TextWrapping = TextWrapping.Wrap };
            if (size > 0) t.FontSize = size;
            if (bold) t.FontWeight = FontWeights.SemiBold;
            if (fg != null) t.Foreground = fg;
            return t;
        }
        public static TextBlock Label(string s) { return new TextBlock { Text = s, Foreground = Muted, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 2) }; }

        public static Button Btn(string s, Action click, bool small = false)
        {
            var b = new Button { Content = s, Padding = small ? new Thickness(6, 1, 6, 1) : new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            if (small) b.FontSize = 11.5;
            if (click != null) b.Click += (o, e) => click();
            return b;
        }

        public static StackPanel Row(params UIElement[] kids)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            foreach (var k in kids) if (k != null) s.Children.Add(k);
            return s;
        }

        /// <summary>A titled card; returns the card and the panel to fill.</summary>
        public static Border Card(string title, out StackPanel body)
        {
            body = new StackPanel();
            if (!string.IsNullOrEmpty(title)) body.Children.Add(new TextBlock { Text = title, FontSize = 15, FontFamily = Theme.Head, Foreground = Accent, Margin = new Thickness(0, 0, 0, 8) });
            return new Border { Background = CardBg, BorderBrush = CardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10, 12, 12), Margin = new Thickness(0, 0, 0, 10), Child = body };
        }

        public static Button Primary(Button b) { b.Style = (Style)Application.Current.FindResource("Primary"); return b; }

        public static Brush LevelBrush(string lv) { return lv == "err" ? Err : lv == "warn" ? Warn : lv == "info" ? Info : Ok; }
        public static string LevelName(string lv) { return lv == "err" ? "Error" : lv == "warn" ? "Check" : "Note"; }

        public static bool Confirm(Window owner, string msg, string title = "TRP3 Editor")
        {
            return MessageBox.Show(owner, msg, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        public static void Alert(Window owner, string msg, MessageBoxImage img = MessageBoxImage.Warning)
        {
            MessageBox.Show(owner, msg, "TRP3 Editor", MessageBoxButton.OK, img);
        }

        /// <summary>Small modal text prompt. Returns null if cancelled.</summary>
        public static string Prompt(Window owner, string title, string label, string initial)
        {
            var w = new Window { Title = title, Owner = owner, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
            var sp = new StackPanel { Margin = new Thickness(14) };
            sp.Children.Add(Label(label));
            var tb = new TextBox { Text = initial ?? "", Width = 420, Padding = new Thickness(3) };
            sp.Children.Add(tb);
            string result = null;
            var ok = Primary(Btn("OK", () => { result = tb.Text; w.DialogResult = true; }));
            ok.IsDefault = true;
            var cancel = Btn("Cancel", () => { w.DialogResult = false; });
            cancel.IsCancel = true;
            var r = Row(ok, cancel); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(r);
            w.Content = sp;
            w.Loaded += (s, e) => { tb.Focus(); tb.SelectAll(); };
            return w.ShowDialog() == true ? result : null;
        }
    }
}

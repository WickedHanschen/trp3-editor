// Settings, icon image cache, About preview renderer and small UI helpers.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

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
        public bool CheckUpdates = true;   // ask GitHub for a newer release at start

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
            var exeDir = AppContext.BaseDirectory;
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS())
                // never inside the .app bundle: that would break its signature
                BaseDir = Path.Combine(home, "Library", "Application Support", "TRP3 Editor");
            else if (CanWrite(exeDir))
                // portable: keep the data next to the program when that folder is writable
                BaseDir = Path.Combine(exeDir, "TRP3 Editor data");
            else if (OperatingSystem.IsWindows())
                BaseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TRP3 Editor");
            else
            {
                var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                BaseDir = Path.Combine(string.IsNullOrEmpty(xdg) ? Path.Combine(home, ".config") : xdg, "trp3-editor");
            }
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
                using var doc = JsonDocument.Parse(File.ReadAllText(FilePath, Encoding.UTF8));
                var d = doc.RootElement;
                string Str(string k) => d.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                double? Num(string k) => d.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null;
                s.WowRoot = Str("wowRoot") ?? s.WowRoot;
                s.Install = Str("install") ?? s.Install;
                s.Width = Num("width") ?? s.Width;
                s.Height = Num("height") ?? s.Height;
                s.Theme = Str("theme") ?? s.Theme;
                s.ThemeMode = Str("themeMode") ?? s.ThemeMode;
                if (d.TryGetProperty("checkUpdates", out var cu) && (cu.ValueKind == JsonValueKind.True || cu.ValueKind == JsonValueKind.False)) s.CheckUpdates = cu.GetBoolean();
                if (d.TryGetProperty("lastProfile", out var lp) && lp.ValueKind == JsonValueKind.Object)
                    foreach (var kv in lp.EnumerateObject()) s.LastProfile[kv.Name] = kv.Value.ValueKind == JsonValueKind.String ? kv.Value.GetString() : kv.Value.ToString();
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                using var ms = new MemoryStream();
                using (var w = new Utf8JsonWriter(ms))
                {
                    w.WriteStartObject();
                    w.WriteString("wowRoot", WowRoot ?? ""); w.WriteString("install", Install ?? "");
                    w.WriteNumber("width", Math.Round(Width)); w.WriteNumber("height", Math.Round(Height));
                    w.WriteStartObject("lastProfile");
                    foreach (var kv in LastProfile) w.WriteString(kv.Key, kv.Value);
                    w.WriteEndObject();
                    w.WriteString("theme", Theme ?? ""); w.WriteString("themeMode", ThemeMode ?? "");
                    w.WriteBoolean("checkUpdates", CheckUpdates);
                    w.WriteEndObject();
                }
                File.WriteAllBytes(FilePath, ms.ToArray());
            }
            catch { }
        }
    }

    // ====================================================================== version and updates (GitHub releases)
    public static class Updates
    {
        public const string Repo = "WickedHanschen/trp3-editor";
        public static readonly string ReleasesUrl = "https://github.com/" + Repo + "/releases";
        public static readonly Version Current = Trim(typeof(Updates).Assembly.GetName().Version ?? new Version(0, 0, 0));
        public static string CurrentText => Current.ToString(3);

        static Version Trim(Version v) => new Version(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));
        static readonly HttpClient http = MakeClient();
        static HttpClient MakeClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("TRP3-Editor/" + CurrentText);
            c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return c;
        }

        public sealed class Release { public Version Version; public string Tag, Url; public bool Newer; }

        /// <summary>The latest published release, or null when GitHub cannot be reached. Sends nothing but the request itself.</summary>
        public static async Task<Release> Latest()
        {
            try
            {
                var json = await http.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases/latest");
                using var doc = JsonDocument.Parse(json);
                var d = doc.RootElement;
                var tag = d.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
                var url = d.TryGetProperty("html_url", out var u) ? u.GetString() : null;
                if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
                v = Trim(v);
                return new Release { Version = v, Tag = tag, Url = url != null && url.StartsWith("https://github.com/") ? url : ReleasesUrl + "/latest", Newer = v > Current };
            }
            catch { return null; }
        }
    }

    // ====================================================================== icon images (zamimg, cached on disk)
    public static class IconImages
    {
        static readonly Dictionary<string, Bitmap> mem = new Dictionary<string, Bitmap>();
        static readonly Dictionary<string, List<Action<Bitmap>>> pending = new Dictionary<string, List<Action<Bitmap>>>();
        static readonly HashSet<string> failed = new HashSet<string>();
        static readonly SemaphoreSlim gate = new SemaphoreSlim(6);
        static readonly HttpClient http = MakeClient();
        static string dir;

        static HttpClient MakeClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("TRP3-Editor");
            return c;
        }

        static string Dir
        {
            get
            {
                if (dir == null) { dir = Path.Combine(Settings.BaseDir, "icon-cache"); Directory.CreateDirectory(dir); }
                return dir;
            }
        }

        /// <summary>Calls back (on the UI thread) with the icon image, or null if it cannot be found.</summary>
        public static void Get(string name, Action<Bitmap> cb)
        {
            if (string.IsNullOrEmpty(name) || !Regex.IsMatch(name, "^[A-Za-z0-9_\\-]+$")) { cb(null); return; }
            var key = name.ToLowerInvariant();
            if (mem.TryGetValue(key, out var bs)) { cb(bs); return; }
            if (failed.Contains(key)) { cb(null); return; }
            var file = Path.Combine(Dir, key + ".jpg");
            if (File.Exists(file))
            {
                try { bs = new Bitmap(file); mem[key] = bs; cb(bs); return; }
                catch { try { File.Delete(file); } catch { } }
            }
            if (pending.TryGetValue(key, out var list)) { list.Add(cb); return; }
            pending[key] = new List<Action<Bitmap>> { cb };
            Task.Run(async () =>
            {
                Bitmap result = null;
                await gate.WaitAsync();
                try
                {
                    var bytes = await http.GetByteArrayAsync("https://wow.zamimg.com/images/wow/icons/large/" + key + ".jpg");
                    var tmp = file + ".tmp";
                    File.WriteAllBytes(tmp, bytes);
                    File.Move(tmp, file, true);
                    result = new Bitmap(file);
                }
                catch { }
                finally { gate.Release(); }
                Dispatcher.UIThread.Post(() =>
                {
                    if (result != null) mem[key] = result; else failed.Add(key);
                    if (pending.TryGetValue(key, out var cbs)) { pending.Remove(key); foreach (var c in cbs) c(result); }
                });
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
            ClipToBounds = true;
            var g = new Grid(); g.Children.Add(img); g.Children.Add(miss);
            Child = g;
            RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        }
        /// <param name="name">icon name (already resolved from a file ID)</param>
        /// <param name="known">false if the icon is not in the game's list</param>
        public void Set(string name, bool known)
        {
            current = name;
            img.Source = null;
            ToolTip.SetTip(this, string.IsNullOrEmpty(name) ? "(no icon)" : name + (known ? "" : "\n(not in this game's icon list)"));
            BorderBrush = known ? Brushes.Black : Brushes.Firebrick;
            miss.Text = known ? "" : "?";
            if (!known || string.IsNullOrEmpty(name)) return;
            var asked = name;
            IconImages.Get(name, bs =>
            {
                if (current != asked) return;
                img.Source = bs;
                if (bs == null) { miss.Text = "?"; BorderBrush = Brushes.DarkOrange; ToolTip.SetTip(this, name + "\n(image could not be downloaded: check your connection)"); }
            });
        }
    }

    // ====================================================================== TRP3 markup preview
    public static class Preview
    {
        static readonly Regex Tok = new Regex(
            "\\{(h[1-3]|p)(?::([lcr]))?\\}|\\{/(h[1-3]|p)\\}|\\{col:([0-9a-fA-F]{6})\\}|\\{/col\\}|\\{icon:([^:}]+):(\\d+)\\}|\\{img:([^:}]+):(\\d+):(\\d+)\\}|\\{link\\*([^*}]*)\\*([^}]*)\\}",
            RegexOptions.Compiled);

        static readonly FontFamily Font = new FontFamily("Georgia, Times New Roman, DejaVu Serif, serif");

        /// <summary>The text as Total RP 3 shows it: a column of paragraphs on the in-game page background.</summary>
        public static Control Render(string text, Func<string, bool> iconKnown)
        {
            var col = new StackPanel();
            var page = new Border
            {
                Padding = new Thickness(18, 14, 18, 14),
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.FromRgb(74, 72, 69), 0), new GradientStop(Color.FromRgb(42, 41, 39), 1) },
                },
                Child = col,
                MinHeight = 60,
            };
            text = (text ?? "").Replace("\r", "");
            TextBlock para = null;
            var colors = new Stack<IBrush>();
            TextBlock NewPara(double size = 14, TextAlignment align = TextAlignment.Left, Thickness? margin = null)
            {
                var t = new TextBlock { FontFamily = Font, FontSize = size, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = align, Margin = margin ?? new Thickness(0), Inlines = new InlineCollection() };
                col.Children.Add(t);
                return t;
            }
            TextBlock P() { return para ??= NewPara(); }
            void AddText(string s)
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
            }
            int pos = 0;
            foreach (Match m in Tok.Matches(text))
            {
                AddText(text.Substring(pos, m.Index - pos));
                pos = m.Index + m.Length;
                if (m.Groups[1].Success)
                {
                    var tag = m.Groups[1].Value;
                    var a = m.Groups[2].Value;
                    double size = tag == "h1" ? 24 : tag == "h2" ? 19 : tag == "h3" ? 16 : 14;
                    para = NewPara(size, a == "c" ? TextAlignment.Center : a == "r" ? TextAlignment.Right : TextAlignment.Left,
                        new Thickness(0, tag == "p" ? 0 : 4, 0, tag == "p" ? 0 : 2));
                    SkipNewline(text, ref pos);
                }
                else if (m.Groups[3].Success)
                {
                    para = null;
                    SkipNewline(text, ref pos);
                }
                else if (m.Groups[4].Success) colors.Push(new SolidColorBrush(Color.Parse("#" + m.Groups[4].Value)));
                else if (m.Value == "{/col}") { if (colors.Count > 0) colors.Pop(); }
                else if (m.Groups[5].Success)
                {
                    var name = m.Groups[5].Value;
                    int.TryParse(m.Groups[6].Value, out var size);
                    size = Math.Max(8, Math.Min(64, size == 0 ? 24 : size));
                    var iv = new IconView(size) { Margin = new Thickness(1, 0, 1, 0) };
                    iv.Set(name, iconKnown(name));
                    P().Inlines.Add(new InlineUIContainer(iv) { BaselineAlignment = BaselineAlignment.Center });
                }
                else if (m.Groups[7].Success)
                {
                    var path = m.Groups[7].Value;
                    if (Regex.IsMatch(path, "HorizontalBreak", RegexOptions.IgnoreCase))
                    {
                        col.Children.Add(new Border
                        {
                            Height = 2, Width = 256, Margin = new Thickness(0, 14, 0, 14), HorizontalAlignment = HorizontalAlignment.Center,
                            Background = new LinearGradientBrush
                            {
                                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                                GradientStops = {
                                    new GradientStop(Colors.Transparent, 0), new GradientStop(Color.FromRgb(182, 155, 92), 0.2),
                                    new GradientStop(Color.FromRgb(243, 220, 154), 0.5), new GradientStop(Color.FromRgb(182, 155, 92), 0.8),
                                    new GradientStop(Colors.Transparent, 1) },
                            },
                        });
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
                        var link = new TextBlock { Text = label, Foreground = new SolidColorBrush(Color.FromRgb(127, 193, 255)), TextDecorations = TextDecorations.Underline, FontFamily = Font, Cursor = new Cursor(StandardCursorType.Hand) };
                        ToolTip.SetTip(link, url);
                        link.PointerPressed += (s, e) => Ui.OpenUrl(link, url);
                        P().Inlines.Add(new InlineUIContainer(link) { BaselineAlignment = BaselineAlignment.TextBottom });
                    }
                    else AddText(label);
                }
            }
            AddText(text.Substring(pos));
            return page;
        }

        static void SkipNewline(string text, ref int pos) { if (pos < text.Length && text[pos] == '\n') pos++; }
    }

    // ====================================================================== UI helpers
    public static class Ui
    {
        // all colours come from the current theme (see Theme.cs)
        public static readonly IBrush Changed = Theme.Changed, Normal = Theme.InputLine, Muted = Theme.Muted, Accent = Theme.Accent,
            Err = Theme.Err, Warn = Theme.Warn, Info = Theme.Info, Ok = Theme.Ok, CardBg = Theme.Card, CardLine = Theme.CardLine;

        public static TextBlock T(string s, double size = 0, bool bold = false, IBrush fg = null)
        {
            var t = new TextBlock { Text = s ?? "", TextWrapping = TextWrapping.Wrap };
            if (size > 0) t.FontSize = size;
            if (bold) t.FontWeight = FontWeight.SemiBold;
            if (fg != null) t.Foreground = fg;
            return t;
        }
        public static TextBlock Label(string s) { return new TextBlock { Text = s, Foreground = Muted, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 2) }; }

        /// <summary>A text block made of runs: add them with Add.</summary>
        public static TextBlock Rich(double size = 0) { var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Inlines = new InlineCollection() }; if (size > 0) t.FontSize = size; return t; }
        public static Run Add(TextBlock t, string s, IBrush fg = null, bool bold = false, double size = 0, IBrush bg = null, bool strike = false)
        {
            t.Inlines ??= new InlineCollection();
            var r = new Run(s ?? "");
            if (fg != null) r.Foreground = fg;
            if (bold) r.FontWeight = FontWeight.SemiBold;
            if (size > 0) r.FontSize = size;
            if (bg != null) r.Background = bg;
            if (strike) r.TextDecorations = TextDecorations.Strikethrough;
            t.Inlines.Add(r);
            return r;
        }

        public static T Tip<T>(this T c, string tip) where T : Control { ToolTip.SetTip(c, tip); return c; }
        public static T Name<T>(this T c, string name) where T : Control { AutomationProperties.SetName(c, name ?? ""); return c; }

        public static Button Btn(string s, Action click, bool small = false)
        {
            var b = new Button { Content = s, Padding = small ? new Thickness(6, 1) : new Thickness(10, 3), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            if (small) b.FontSize = 12.5;
            // a button that is only a symbol (arrows, cross, sun, moon): draw it with a symbol font
            if (!string.IsNullOrEmpty(s) && s.Length <= 2 && s.All(c => c > 0x2000)) { b.FontFamily = Theme.Symbol; b.FontSize = small ? 13 : 15; }
            if (click != null) b.Click += (o, e) => click();
            return b;
        }

        /// <summary>A button that looks like a link.</summary>
        public static Button Link(string s, Action click)
        {
            var b = new Button { Content = s, HorizontalAlignment = HorizontalAlignment.Left };
            b.Classes.Add("link");
            b.Click += (o, e) => click();
            return b;
        }

        public static StackPanel Row(params Control[] kids)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            foreach (var k in kids) if (k != null) s.Children.Add(k);
            return s;
        }

        /// <summary>A titled card; returns the card and the panel to fill.</summary>
        public static Border Card(string title, out StackPanel body)
        {
            body = new StackPanel();
            if (!string.IsNullOrEmpty(title)) body.Children.Add(new TextBlock { Text = title, FontSize = 16, FontFamily = Theme.Head, Foreground = Accent, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });
            return new Border { Background = CardBg, BorderBrush = CardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10, 12, 12), Margin = new Thickness(0, 0, 0, 10), Child = body };
        }

        public static Button Primary(Button b) { b.Classes.Add("accent"); return b; }

        public static IBrush LevelBrush(string lv) { return lv == "err" ? Err : lv == "warn" ? Warn : lv == "info" ? Info : Ok; }
        public static string LevelName(string lv) { return lv == "err" ? "Error" : lv == "warn" ? "Check" : "Note"; }

        // ------------------------------------------------------------------ windows and dialogs
        /// <summary>A dialog window with the app's look. sizeToContent: the window takes the size of its content.</summary>
        public static Window Dialog(string title, double width = double.NaN, double height = double.NaN)
        {
            var w = new Window
            {
                Title = title, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Icon = MainWindow.AppIcon,
            };
            if (double.IsNaN(width) && double.IsNaN(height)) { w.SizeToContent = SizeToContent.WidthAndHeight; w.CanResize = false; }
            else if (double.IsNaN(height)) { w.Width = width; w.SizeToContent = SizeToContent.Height; }
            else { w.Width = width; w.Height = height; }
            w.Opened += (s, e) => Theme.Caption(w);
            return w;
        }

        /// <summary>Shows a dialog over owner (or alone, if there is none) and waits until it closes.</summary>
        public static async Task Show(Window w, Window owner)
        {
            if (owner != null && owner.IsVisible) { await w.ShowDialog(owner); return; }
            var done = new TaskCompletionSource<bool>();
            w.Closed += (s, e) => done.TrySetResult(true);
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.Show();
            await done.Task;
        }

        static async Task<bool> Message(Window owner, string msg, string title, bool question, string level)
        {
            var w = Dialog(title);
            AutomationProperties.SetAutomationId(w, "message");   // how the UI tests find a message
            var sp = new StackPanel { Margin = new Thickness(18, 16, 18, 14), MaxWidth = 560 };
            var row = new DockPanel();
            var mark = new TextBlock
            {
                Text = question ? "?" : level == "info" ? "i" : "!", FontFamily = Theme.Head, FontSize = 22, FontWeight = FontWeight.Bold,
                Foreground = question || level == "info" ? Accent : level == "err" ? Err : Warn, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top,
            };
            DockPanel.SetDock(mark, Dock.Left);
            row.Children.Add(mark);
            row.Children.Add(new SelectableTextBlock { Text = msg, TextWrapping = TextWrapping.Wrap, MaxWidth = 500 });
            sp.Children.Add(row);
            bool result = false;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            if (question)
            {
                var yes = Primary(Btn("Yes", () => { result = true; w.Close(); }));
                var no = Btn("No", () => w.Close()); no.IsCancel = true; no.IsDefault = true;
                buttons.Children.Add(no); buttons.Children.Add(yes);
                w.Opened += (s, e) => no.Focus();
            }
            else
            {
                var ok = Primary(Btn("OK", () => w.Close())); ok.IsDefault = true; ok.IsCancel = true;
                buttons.Children.Add(ok);
                w.Opened += (s, e) => ok.Focus();
            }
            sp.Children.Add(buttons);
            w.Content = sp;
            await Show(w, owner);
            return result;
        }

        public static Task<bool> Confirm(Window owner, string msg, string title = "TRP3 Editor") { return Message(owner, msg, title, true, null); }
        /// <param name="level">"warn", "err" or "info"</param>
        public static Task Alert(Window owner, string msg, string level = "warn") { return Message(owner, msg, "TRP3 Editor", false, level); }

        /// <summary>Small modal text prompt. Returns null if cancelled.</summary>
        public static async Task<string> Prompt(Window owner, string title, string label, string initial)
        {
            var w = Dialog(title);
            var sp = new StackPanel { Margin = new Thickness(14) };
            sp.Children.Add(Label(label));
            var tb = new TextBox { Text = initial ?? "", Width = 420 }.Name(label);
            sp.Children.Add(tb);
            string result = null;
            var ok = Primary(Btn("OK", () => { result = tb.Text; w.Close(); }));
            ok.IsDefault = true;
            var cancel = Btn("Cancel", () => w.Close());
            cancel.IsCancel = true;
            var r = Row(cancel, ok); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(r);
            w.Content = sp;
            w.Opened += (s, e) => { tb.Focus(); tb.SelectAll(); };
            await Show(w, owner);
            return result;
        }

        // ------------------------------------------------------------------ system: browser, folders, clipboard
        public static void OpenUrl(Visual from, string url)
        {
            try { TopLevel.GetTopLevel(from)?.Launcher.LaunchUriAsync(new Uri(url)); } catch { }
        }

        public static void OpenFolder(Visual from, string dir)
        {
            try { TopLevel.GetTopLevel(from)?.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(dir)); } catch { }
        }
    }
}

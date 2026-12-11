// TRP3 Editor - cross-platform application (Avalonia).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Trp3Editor
{
    public static class Program
    {
        public static string ShotFile, ShotProfile, SettingsOverride, ThemeOverride;
        public static int ShotTab = -1;
        public static bool ShotComp;   // --mode companions: start in companion mode

        [STAThread]
        public static int Main(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--settings") SettingsOverride = args[++i];
                else if (args[i] == "--shot") ShotFile = args[++i];
                else if (args[i] == "--tab") ShotTab = int.Parse(args[++i]);
                else if (args[i] == "--profile") ShotProfile = args[++i];
                else if (args[i] == "--theme") ThemeOverride = args[++i];
                else if (args[i] == "--mode") ShotComp = args[++i] == "companions";
                else if (args[i] == "--theme-report") { File.WriteAllText(args[++i], Trp3Editor.Theme.ContrastReport()); return 0; }
            }
            Settings.InitPaths(SettingsOverride);
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
        }
    }

    public sealed class App : Application
    {
        public override void Initialize()
        {
            Name = "TRP3 Editor";
            Styles.Add(new FluentTheme { DensityStyle = DensityStyle.Compact });
            Styles.Add(new ColorPickerStyles());
            var st = Settings.Load();
            if (Program.ThemeOverride != null) { var parts = Program.ThemeOverride.Split(':'); st.Theme = parts[0]; st.ThemeMode = parts.Length > 1 ? parts[1] : ""; }
            Trp3Editor.Theme.Init(this, st.Theme, st.ThemeMode);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
            {
                d.ShutdownMode = ShutdownMode.OnMainWindowClose;
                var w = new MainWindow();
                d.MainWindow = w;
                Dispatcher.UIThread.UnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    // the details go to error.log in the app data folder, for a bug report
                    try { File.AppendAllText(Path.Combine(Settings.BaseDir, "error.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + typeof(App).Assembly.GetName().Version + Environment.NewLine + e.Exception + Environment.NewLine + Environment.NewLine); } catch { }
                    Console.Error.WriteLine(e.Exception);
                    _ = Ui.Alert(w, "Unexpected error (this operation did not write any file):\n\n" + e.Exception.Message, "err");
                };
            }
            base.OnFrameworkInitializationCompleted();
        }
    }

    public sealed class MainWindow : Window
    {
        public static readonly WindowIcon AppIcon = LoadIcon();
        static WindowIcon LoadIcon()
        {
            try { using (var s = AssetLoader.Open(new Uri("avares://TRP3Editor/Assets/icon.png"))) return new WindowIcon(new Bitmap(s)); }
            catch { return null; }
        }

        Settings S;
        List<Install> installs = new List<Install>();
        Install inst;
        SavedFile file;
        IconList icons;
        List<KeyValuePair<int, string>> backgrounds;
        TextBox aboutFocus;
        readonly Dictionary<string, IconList> iconCache = new Dictionary<string, IconList>();
        Profile cur;
        bool wowOpen, suppress, staleShown, closeOk;
        bool comp;   // false = character profiles, true = companion profiles
        Button btnChars, btnComps;
        readonly Dictionary<string, Dictionary<string, string>> registerCache = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>The profiles of the current mode.</summary>
        List<Profile> List { get { return file == null ? new List<Profile>() : comp ? file.Companions : file.Profiles; } }
        string LastKey { get { return inst == null ? "" : inst.Key + (comp ? "|comp" : ""); } }

        ComboBox cbInstall, cbProfile;
        Button btnVersion;
        Updates.Release newRelease;
        TextBlock wowText, dirtyText;
        Button btnSave, btnUndo;
        Border banner; TextBlock bannerText; StackPanel bannerButtons;
        TabControl tabs;
        StackPanel side;
        DockPanel rootPanel;
        readonly DispatcherTimer poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };

        static readonly string[] TabNames = { "Characteristics", "Traits", "Character", "Glances & style", "About", "Notes", "Checks" };
        static readonly string[] CompTabNames = { "Profile", "Glances", "Links", "Checks" };

        void SetTabs()
        {
            suppress = true;
            tabs.Items.Clear();
            foreach (var n in comp ? CompTabNames : TabNames) tabs.Items.Add(new TabItem { Header = n });
            tabs.SelectedIndex = 0;
            suppress = false;
        }

        void SetProfileMode(bool companions)
        {
            if (companions == comp) return;
            comp = companions;
            ShowModeButtons();
            SetTabs();
            if (file != null)
            {
                var want = S.LastProfile.TryGetValue(LastKey, out var saved) ? saved : null;
                cur = List.FirstOrDefault(p => p.Id == want) ?? Sorted().FirstOrDefault();
            }
            RenderAll();
        }

        static void Toggle(Button b, bool on)
        {
            if (on) { b.Background = Trp3Editor.Theme.Sel; b.Foreground = Trp3Editor.Theme.Accent; b.BorderBrush = Trp3Editor.Theme.Accent; }
            else { b.ClearValue(BackgroundProperty); b.ClearValue(ForegroundProperty); b.ClearValue(BorderBrushProperty); }
        }

        void ShowModeButtons()
        {
            Toggle(btnChars, !comp);
            Toggle(btnComps, comp);
        }

        public MainWindow()
        {
            S = Settings.Load();
            Title = "TRP3 Editor";
            Icon = AppIcon;
            Width = Math.Max(900, S.Width); Height = Math.Max(600, S.Height);
            MinWidth = 900; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            BuildChrome();
            soon.Tick += (s, e) => { soon.Stop(); RefreshHeaders(); RenderSide(); RefreshProfileLabels(); };
            poll.Tick += (s, e) => Poll();
            Opened += (s, e) => { Trp3Editor.Theme.Caption(this); Start(); };
            Closing += OnClosing;
        }

        // ================================================================== layout
        void BuildChrome()
        {
            var root = rootPanel = new DockPanel { Background = Trp3Editor.Theme.Bg };
            var top = new Border { Background = Trp3Editor.Theme.Panel, BorderBrush = Trp3Editor.Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(10, 7, 10, 7) };
            var tg = new Grid();
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star), MinWidth = 120, MaxWidth = 520 });
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(new TextBlock { Text = "TRP3 Editor", FontFamily = Trp3Editor.Theme.Head, FontSize = 20, Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            // the version; it turns into "update available" when GitHub has a newer release
            btnVersion = Ui.Link("v" + Updates.CurrentText, () => Ui.OpenUrl(this, newRelease?.Url ?? Updates.ReleasesUrl));
            btnVersion.FontSize = 12; btnVersion.Foreground = Ui.Muted; btnVersion.VerticalAlignment = VerticalAlignment.Center; btnVersion.Margin = new Thickness(0, 4, 10, 0);
            btnVersion.Tip("TRP3 Editor " + Updates.CurrentText + ". Opens the releases page on GitHub.").Name("Version");
            left.Children.Add(btnVersion);
            cbInstall = new ComboBox { Width = 190, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }.Tip("Game version and account").Name("Game version and account");
            // both lists are rebuilt when the window is redrawn: do that once the list has finished its own selection,
            // never inside its SelectionChanged (Avalonia then fails with "Index was out of range")
            cbInstall.SelectionChanged += (s, e) => { if (!suppress) Dispatcher.UIThread.Post(OnInstallChanged); };
            cbProfile = new ComboBox { Margin = new Thickness(0, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center }.Tip("Profile").Name("Profile");
            cbProfile.SelectionChanged += (s, e) =>
            {
                if (suppress) return;
                if (cbProfile.SelectedItem is ComboBoxItem it) Dispatcher.UIThread.Post(() => SelectProfile((Profile)it.Tag));
            };
            left.Children.Add(cbInstall);
            btnChars = Ui.Btn("Characters", () => SetProfileMode(false)).Tip("Character profiles");
            btnComps = Ui.Btn("Companions", () => SetProfileMode(true)).Tip("Companion profiles (pets and mounts)");
            btnChars.Margin = new Thickness(0); btnComps.Margin = new Thickness(0, 0, 8, 0);
            left.Children.Add(btnChars); left.Children.Add(btnComps);
            Grid.SetColumn(left, 0); tg.Children.Add(left);
            Grid.SetColumn(cbProfile, 1); tg.Children.Add(cbProfile);
            var mid = new StackPanel { Orientation = Orientation.Horizontal };
            mid.Children.Add(Ui.Btn("New…", NewProfile).Tip("New profile (character or companion, depending on the mode)"));
            wowText = Ui.Rich(); wowText.VerticalAlignment = VerticalAlignment.Center; wowText.Margin = new Thickness(6, 0, 0, 0); wowText.TextWrapping = TextWrapping.NoWrap;
            mid.Children.Add(wowText);
            Grid.SetColumn(mid, 2); tg.Children.Add(mid);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            dirtyText = new TextBlock { Foreground = Ui.Warn, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            right.Children.Add(dirtyText);
            btnUndo = Ui.Btn("Discard changes", UndoAll);
            btnSave = Ui.Primary(Ui.Btn("Save", DoSave)); btnSave.Padding = new Thickness(18, 3);
            right.Children.Add(btnUndo);
            right.Children.Add(btnSave);
            // one switch for the light and dark versions: it shows (and is named after) the version it switches to
            var btnMode = Ui.Btn("", () => SetMode(Trp3Editor.Theme.Current.Dark ? "light" : "dark"));
            btnMode.MinWidth = 34; btnMode.HorizontalContentAlignment = HorizontalAlignment.Center; btnMode.FontFamily = Trp3Editor.Theme.Symbol; btnMode.FontSize = 17; btnMode.Padding = new Thickness(8, 0);
            Action showMode = () =>
            {
                bool dark = Trp3Editor.Theme.Current.Dark;
                btnMode.Content = dark ? "☀" : "☾";
                btnMode.Tip(dark ? "Switch to the light version of the theme" : "Switch to the dark version of the theme").Name(dark ? "Light" : "Dark");
            };
            showMode(); Trp3Editor.Theme.Changed_ += showMode;
            right.Children.Add(btnMode);
            var themeMenu = new ContextMenu { Placement = PlacementMode.BottomEdgeAlignedRight };
            Button btnTheme = null;
            btnTheme = Ui.Btn("Theme ▾", () => { FillThemeMenu(themeMenu); themeMenu.Open(btnTheme); }).Tip("Change the look of the editor");
            right.Children.Add(btnTheme);
            right.Children.Add(Ui.Btn("Settings", OpenSettings));
            Grid.SetColumn(right, 4); tg.Children.Add(right);
            top.Child = tg;
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            banner = new Border { IsVisible = false, Padding = new Thickness(12, 7, 12, 7), BorderThickness = new Thickness(0, 0, 0, 1) };
            var bp = new DockPanel();
            bannerButtons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(bannerButtons, Dock.Right);
            bp.Children.Add(bannerButtons);
            bannerText = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            bp.Children.Add(bannerText);
            banner.Child = bp;
            DockPanel.SetDock(banner, Dock.Top);
            root.Children.Add(banner);

            side = new StackPanel { Margin = new Thickness(12) };
            var sideScroll = new ScrollViewer { Content = side, Width = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = Trp3Editor.Theme.Panel };
            var sideBorder = new Border { BorderBrush = Trp3Editor.Theme.Line, BorderThickness = new Thickness(1, 0, 0, 0), Child = sideScroll };
            DockPanel.SetDock(sideBorder, Dock.Right);
            root.Children.Add(sideBorder);

            tabs = new TabControl { Margin = new Thickness(10, 4, 10, 10), Background = Brushes.Transparent };
            comp = Program.ShotComp;
            SetTabs(); ShowModeButtons();
            tabs.SelectionChanged += (s, e) => { if (e.Source == tabs && !suppress) RenderTab(); };
            root.Children.Add(tabs);
            Content = root;
        }

        void ShowBanner(string msg, bool err, params (string text, Action act)[] actions)
        {
            banner.IsVisible = true;
            banner.Background = err ? Trp3Editor.Theme.BannerErr : Trp3Editor.Theme.BannerWarn;
            banner.BorderBrush = err ? Ui.Err : Ui.Warn;
            bannerText.Text = msg;
            bannerButtons.Children.Clear();
            foreach (var a in actions) bannerButtons.Children.Add(Ui.Btn(a.text, a.act, true));
        }
        void HideBanner() { banner.IsVisible = false; }

        void SetMode(string mode)
        {
            Trp3Editor.Theme.Apply(Trp3Editor.Theme.Current.Key, mode);
            S.Theme = Trp3Editor.Theme.Current.Key; S.ThemeMode = mode; S.Save();
        }

        /// <summary>Fills the theme menu once; later calls only move the check mark.</summary>
        void FillThemeMenu(ContextMenu menu)
        {
            if (menu.Items.Count == 0)
            {
                string group = null;
                foreach (var t in Trp3Editor.Theme.Families)
                {
                    if (group != null && t.Group != group)
                        menu.Items.Add(new MenuItem { Header = t.Group == "class" ? "Class colors" : "", IsEnabled = false, FontFamily = Trp3Editor.Theme.Head, FontSize = 13 });
                    group = t.Group;
                    var key = t.Key;
                    var mi = new MenuItem { Tag = t }.Name(t.Name);
                    mi.Click += (s, e) => { menu.Close(); Trp3Editor.Theme.Apply(key, Trp3Editor.Theme.Current.Dark ? "dark" : "light"); S.Theme = key; S.ThemeMode = Trp3Editor.Theme.Current.Dark ? "dark" : "light"; S.Save(); };
                    menu.Items.Add(mi);
                }
            }
            foreach (var mi in menu.Items.OfType<MenuItem>())
                if (mi.Tag is ThemeDef t) mi.Header = (Trp3Editor.Theme.Current.Key == t.Key ? "✓  " : "     ") + t.Name;
        }

        // ================================================================== start, installations, loading
        void Start()
        {
            if (string.IsNullOrEmpty(S.WowRoot) || !Directory.Exists(S.WowRoot))
            {
                var g = Wow.GuessRoot();
                if (g != null) { S.WowRoot = g; S.Save(); }
            }
            if (Program.ShotTab >= 0) { suppress = true; tabs.SelectedIndex = Program.ShotTab; suppress = false; }
            if (S.CheckUpdates && (Program.ShotFile == null || Environment.GetEnvironmentVariable("TRP3_SHOT_UPDATES") == "1")) CheckForUpdate(false);
            RefreshInstalls();
            if (installs.Count == 0)
            {
                ShowBanner("No Total RP 3 profiles found. Choose your World of Warcraft folder in Settings.", true, ("Settings", OpenSettings));
                RenderAll();
            }
            poll.Start();
            if (Program.ShotFile != null) TakeShot();
        }

        void RefreshInstalls()
        {
            installs = Wow.Discover(S.WowRoot);
            suppress = true;
            cbInstall.Items.Clear();
            foreach (var i in installs) cbInstall.Items.Add(new ComboBoxItem { Content = i.ToString(), Tag = i }.Tip(i.SvFile));
            var sel = installs.FirstOrDefault(i => i.Key == S.Install) ?? installs.FirstOrDefault();
            if (sel != null) cbInstall.SelectedIndex = installs.IndexOf(sel);
            suppress = false;
            if (sel != null) LoadInstall(sel, false);
        }

        async void OnInstallChanged()
        {
            if (!(cbInstall.SelectedItem is ComboBoxItem it)) return;
            var ni = (Install)it.Tag;
            if (inst != null && ni.Key == inst.Key) return;
            if (AnyDirty() && !await Ui.Confirm(this, "You have unsaved changes. Switch game and lose them?"))
            {
                suppress = true; cbInstall.SelectedIndex = installs.FindIndex(x => x.Key == inst.Key); suppress = false;
                return;
            }
            LoadInstall(ni, false);
        }

        void LoadInstall(Install ni, bool keepSel)
        {
            inst = ni;
            S.Install = ni.Key; S.Save();
            var keepId = keepSel && cur != null ? cur.Id : null;
            file = null; cur = null; staleShown = false;
            HideBanner();
            try { file = TrpFile.Load(ni.SvFile); }
            catch (Exception x)
            {
                ShowBanner("Cannot read " + ni.SvFile + ": " + x.Message, true);
                RenderAll();
                return;
            }
            icons = null;
            if (ni.IconFile != null && !iconCache.TryGetValue(ni.IconFile, out icons))
            {
                try { icons = IconList.Load(ni.IconFile); iconCache[ni.IconFile] = icons; }
                catch (Exception x) { icons = null; ShowBanner("Cannot read the icon list: " + x.Message, true); }
            }
            backgrounds = Trp.LoadBackgrounds(ni.Root, ni.FlavorDir);
            var wantId = keepId ?? (S.LastProfile.TryGetValue(LastKey, out var saved) ? saved : null);
            cur = List.FirstOrDefault(p => p.Id == wantId) ?? Sorted().FirstOrDefault();
            if (Program.ShotProfile != null) cur = List.FirstOrDefault(p => p.Name == Program.ShotProfile) ?? cur;
            var msgs = new List<string>();
            if (file.ReadOnly != "") msgs.Add("The file is open read-only: " + file.ReadOnly + ".");
            var bad = file.All.SelectMany(p => p.Blocks.Values.Where(b => b.Err != "").Select(b => p.Label + " / " + b.Key + ": " + b.Err)).ToList();
            if (bad.Count > 0) msgs.Add("Some blocks cannot be edited: " + string.Join(" · ", bad));
            if (ni.IconFile == null) msgs.Add("Total RP 3's icon list was not found for " + ni.FlavorName + ": icons are not checked.");
            if (msgs.Count > 0) ShowBanner(string.Join("\n", msgs), file.ReadOnly != "" || bad.Count > 0);
            wowOpen = Wow.IsRunning(ni.FlavorDir);
            RenderAll();
        }

        IEnumerable<Profile> Sorted()
        {
            if (file == null) return Enumerable.Empty<Profile>();
            Func<Profile, int> rank = p => p.Deleted ? 3 : p.IsNew ? 0 : (p.IsDefault || p.Name == "Default profile") ? 2 : 1;
            return List.OrderBy(rank).ThenBy(p => p.Label, StringComparer.CurrentCultureIgnoreCase);
        }

        bool AnyDirty() { return file != null && (file.All.Any(p => p.Dirty) || file.Characters.Any(c => c.Dirty)); }

        void SelectProfile(Profile p)
        {
            if (p == cur) return;
            cur = p;
            if (inst != null && p != null && !p.IsNew) { S.LastProfile[LastKey] = p.Id; S.Save(); }
            RenderAll();
        }

        // ================================================================== polling (game running, file changed on disk)
        void Poll()
        {
            if (inst == null) return;
            bool w = Wow.IsRunning(inst.FlavorDir);
            if (w != wowOpen) { wowOpen = w; UpdateDirty(); }
            if (file != null && !staleShown && File.Exists(inst.SvFile) && TrpFile.MtimeOf(inst.SvFile) != file.Mtime)
            {
                staleShown = true;
                ShowBanner("The file changed on disk since you opened it (WoW may have rewritten it when it closed).", false,
                    (AnyDirty() ? "Reload (lose my changes)" : "Reload from disk", async () =>
                    {
                        if (!AnyDirty() || await Ui.Confirm(this, "Your unsaved changes will be lost. Reload?")) LoadInstall(inst, true);
                    }));
            }
        }

        // ================================================================== rendering
        void RenderAll()
        {
            RefreshProfileCombo();
            UpdateDirty();
            RefreshHeaders();
            RenderTab();
            RenderSide();
        }

        string ProfileLabel(Profile p)
        {
            var label = p.Deleted ? "✕ " + p.Label + " (will be deleted)" : (p.Dirty ? "● " : "") + p.Label + (p.IsNew ? " (new, not saved)" : "");
            if (p.Comp)
            {
                var links = LinkList(p);
                if (links.Count > 0) label += "  —  " + string.Join(", ", links.Select(l => l.Value));
                return label;
            }
            if (file.Chars.TryGetValue(p.Id, out var used) && used.Count > 0) label += "  —  " + string.Join(", ", used.Select(CharLabel));
            return label;
        }

        /// <summary>The companions linked to a companion profile, as (ID, description).</summary>
        static List<KeyValuePair<string, string>> LinkList(Profile p)
        {
            var o = new List<KeyValuePair<string, string>>();
            if (p.Links == null) return o;
            foreach (var it in p.Links.KeyedItems())
            {
                var id = Convert.ToString(it.Key, System.Globalization.CultureInfo.InvariantCulture);
                var type = it.Val.Kind == LKind.Str ? it.Val.S : it.Val.Raw;
                var d = LinkTypeName(type) + " · " + (type == "MOUNT" ? "spell " + id : id);
                o.Add(new KeyValuePair<string, string>(id, d));
            }
            return o;
        }
        static string CharLabel(string c) { int i = c.LastIndexOf('-'); return i > 0 ? c.Substring(0, i) + " (" + c.Substring(i + 1) + ")" : c; }

        void RefreshProfileCombo()
        {
            suppress = true;
            cbProfile.Items.Clear();
            if (file != null)
                foreach (var p in Sorted())
                {
                    var it = new ComboBoxItem { Content = ProfileLabel(p), Tag = p };
                    cbProfile.Items.Add(it);
                    if (p == cur) cbProfile.SelectedItem = it;
                }
            suppress = false;
        }
        void RefreshProfileLabels()
        {
            if (file == null) return;
            foreach (var it in cbProfile.Items.OfType<ComboBoxItem>()) { var l = ProfileLabel((Profile)it.Tag); if ((string)it.Content != l) it.Content = l; }
        }

        void UpdateDirty()
        {
            int np = file == null ? 0 : file.All.Count(p => p.Dirty);
            int nc = file == null ? 0 : file.Characters.Count(c => c.Dirty);
            int n = np + nc;
            var parts = new List<string>();
            if (np > 0) parts.Add(np + (np == 1 ? " profile" : " profiles"));
            if (nc > 0) parts.Add(nc + (nc == 1 ? " character's profile choice" : " characters' profile choices"));
            dirtyText.Text = n == 0 ? "" : string.Join(" and ", parts) + " not saved";
            if (file != null)
            {
                btnChars.Content = (file.Profiles.Any(p => p.Dirty) || nc > 0 || (file.AccountNotes != null && file.AccountNotes.Dirty) ? "● " : "") + "Characters";
                btnComps.Content = (file.Companions.Any(p => p.Dirty) ? "● " : "") + "Companions";
            }
            btnSave.IsEnabled = n > 0 && file.ReadOnly == "" && !wowOpen;
            ToolTip.SetTip(btnSave, wowOpen ? "WoW " + inst.FlavorName + " is running: close it to save" : (file != null && file.ReadOnly != "") ? "The file is read-only" : n == 0 ? "No changes" : "Save the changes");
            btnUndo.IsEnabled = n > 0;
            wowText.Inlines.Clear();
            if (inst == null) return;
            Ui.Add(wowText, "● ", wowOpen ? Ui.Err : Ui.Ok);
            Ui.Add(wowText, inst.FlavorName + (wowOpen ? " running" : " closed"));
            ToolTip.SetTip(wowText, wowOpen ? "The game is running: saving is blocked until you close it." : "The game is closed: you can save.");
        }

        void Changed(bool rerender)
        {
            UpdateDirty();
            if (rerender) RenderTab();
            soon.Stop(); soon.Start();
        }

        void RefreshHeaders()
        {
            int n = cur == null ? 0 : Checker.Run(cur, icons).Count(c => c.Level != "info");
            ((TabItem)tabs.Items[tabs.Items.Count - 1]).Header = n > 0 ? "Checks (" + n + ")" : "Checks";
        }

        static ScrollViewer Scroll(Control c)
        {
            return new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        void RenderTab()
        {
            var ti = tabs.SelectedItem as TabItem;
            if (ti == null) { suppress = true; tabs.SelectedIndex = 0; suppress = false; ti = (TabItem)tabs.SelectedItem; }
            foreach (var t in tabs.Items.OfType<TabItem>()) if (t != ti) t.Content = null;
            var body = new StackPanel { Margin = new Thickness(2, 10, 12, 20) };
            int idx = tabs.SelectedIndex;
            if (cur == null)
            {
                if (file == null) body.Children.Add(Ui.T("No file open.", 0, false, Ui.Muted));
                else if (comp && !file.HasCompanionList) body.Children.Add(Ui.T("This file has no companion list yet: log in once with Total RP 3 in this game version, then come back.", 0, false, Ui.Warn));
                else if (comp)
                {
                    body.Children.Add(Ui.Card("Companion profiles", out var ec));
                    ec.Children.Add(Ui.T("There are no companion profiles yet. A companion profile gives a name, a title, glances and a description to a pet, a battle pet or a mount.", 0, false, Ui.Muted));
                    var nb = Ui.Btn("New companion profile…", NewProfile); nb.HorizontalAlignment = HorizontalAlignment.Left; nb.Margin = new Thickness(0, 8, 0, 0);
                    ec.Children.Add(nb);
                }
                else body.Children.Add(Ui.T("No profiles.", 0, false, Ui.Muted));
            }
            else if (cur.Deleted)
            {
                body.Children.Add(Ui.Card(cur.Label, out var dc));
                dc.Children.Add(Ui.T("This profile will be deleted when you save.", 0, true, Ui.Err));
                var keep = Ui.Btn("Keep this profile", () => KeepProfile(cur)); keep.HorizontalAlignment = HorizontalAlignment.Left; keep.Margin = new Thickness(0, 8, 0, 0);
                dc.Children.Add(keep);
            }
            else if (comp)
            {
                string need = new[] { "data", "PE", null, null }[idx];
                var b = need == null ? null : cur.B(need);
                if (need != null && b == null) body.Children.Add(Ui.T("This companion profile has no \"" + need + "\" block.", 0, false, Ui.Warn));
                else if (b != null && b.Err != "") body.Children.Add(Ui.T("The \"" + need + "\" block cannot be edited: " + b.Err, 0, false, Ui.Err));
                else
                    switch (idx)
                    {
                        case 0: ti.Content = CompTabProfile(); return;
                        case 1: GlanceEditor(body, b.Node, b.OrigNode, () => b.Node); break;
                        case 2: CompTabLinks(body); break;
                        case 3: TabChecks(body); break;
                    }
            }
            else
            {
                string need = new[] { "characteristics", "characteristics", "character", "misc", "about", null, null }[idx];
                var b = need == null ? null : cur.B(need);
                if (need != null && b == null) body.Children.Add(Ui.T("This profile has no \"" + need + "\" block.", 0, false, Ui.Warn));
                else if (b != null && b.Err != "") body.Children.Add(Ui.T("The \"" + need + "\" block cannot be edited: " + b.Err, 0, false, Ui.Err));
                else
                {
                    switch (idx)
                    {
                        case 0: TabChars(body); break;
                        case 1: TabTraits(body); break;
                        case 2: TabCharacter(body); break;
                        case 3: TabGlance(body); break;
                        case 4: ti.Content = TabAbout(); return;
                        case 5: TabNotes(body); break;
                        case 6: TabChecks(body); break;
                    }
                }
            }
            ti.Content = Scroll(body);
        }

        void RenderSide()
        {
            side.Children.Clear();
            if (cur == null || file == null) return;
            var p = cur;
            void Kv(string k, string v)
            {
                side.Children.Add(Ui.Label(k));
                side.Children.Add(new SelectableTextBlock { Text = v, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            }
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var iv = new IconView(44) { Margin = new Thickness(0, 0, 10, 0) };
            var ic = p.Comp ? p.Node("data")?.GetStr("IC") : p.CharStr("IC");
            iv.Set(icons == null ? ic : icons.NameOf(ic), icons == null || icons.Exists(ic));
            DockPanel.SetDock(iv, Dock.Left);
            head.Children.Add(iv);
            head.Children.Add(new TextBlock { Text = p.Label, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            side.Children.Add(head);
            Kv("ID", p.Id + (p.IsNew ? "  (new, from " + p.SourceName + ")" : ""));
            if (p.Comp)
            {
                var links = LinkList(p);
                Kv("Linked to", links.Count > 0 ? string.Join("\n", links.Select(l => l.Value)) : "— (see the Links tab)");
            }
            else
            {
                Kv("Used by", file.Chars.TryGetValue(p.Id, out var used) && used.Count > 0 ? string.Join(", ", used.Select(CharLabel)) : "—");
                var chg = file.Characters.Where(c => c.Dirty && (c.ProfileId == p.Id || c.OrigProfileId == p.Id)).ToList();
                if (chg.Count > 0) side.Children.Add(new TextBlock { Text = "Not saved yet: " + string.Join(", ", chg.Select(c => CharLabel(c.Key) + (c.ProfileId == p.Id ? " (added)" : " (moved away)"))), TextWrapping = TextWrapping.Wrap, Foreground = Ui.Changed, FontSize = 12.5, Margin = new Thickness(0, -6, 0, 10) });
            }
            Kv("Block versions (v)", string.Join("\n", p.Blocks.Values.Where(b => b.Versioned).Select(b =>
                b.Key + ": " + Lua.FormatNum(b.OrigV) + (b.Dirty && !p.IsNew ? " → " + Lua.FormatNum(b.OrigV + 1) : ""))));
            Kv("File", inst.SvFile);
            if (p.Name == "Default profile" || p.IsDefault)
                side.Children.Add(new TextBlock { Text = "Default profile: TRP3 uses it for characters without a profile and rewrites its name, race, class and icon at every login.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Warn, Margin = new Thickness(0, 0, 0, 10) });
            void AllProfiles()
            {
                var gp = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                gp.Children.Add(Ui.Label("All " + inst.FlavorName + " profiles"));
                void AddG(Button bt) { bt.HorizontalAlignment = HorizontalAlignment.Stretch; bt.HorizontalContentAlignment = HorizontalAlignment.Center; bt.Margin = new Thickness(0, 0, 0, 6); gp.Children.Add(bt); }
                if (!comp) AddG(Ui.Btn("Characters and profiles…", () => ChooseCharacters(p)));
                AddG(Ui.Btn("Import profiles…", ImportProfiles));
                AddG(Ui.Btn("Export all profiles…", () => ExportProfiles(file.Profiles.Concat(file.Companions).ToList(), "Export all profiles",
                    "TRP3 profiles - " + inst.FlavorName + " - " + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))));
                side.Children.Add(gp);
            }
            if (p.Deleted)
            {
                side.Children.Add(new TextBlock { Text = "This profile will be deleted when you save.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Err, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
                side.Children.Add(Ui.Btn("Keep this profile", () => KeepProfile(p)));
                AllProfiles();
                return;
            }
            var acts = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            void AddAct(Button bt) { bt.HorizontalAlignment = HorizontalAlignment.Stretch; bt.HorizontalContentAlignment = HorizontalAlignment.Center; bt.Margin = new Thickness(0, 0, 0, 6); acts.Children.Add(bt); }
            if (!p.IsNew) AddAct(Ui.Btn("Duplicate profile…", DuplicateProfile));
            var del = Ui.Btn(p.IsNew ? "Delete this new profile" : "Delete profile…", () => DeleteProfile(p));
            if (p.IsDefault) { del.IsEnabled = false; del.Tip("The default profile cannot be deleted"); }
            AddAct(del);
            if (p.Dirty && !p.IsNew) AddAct(Ui.Btn("Discard changes to this profile", () => ResetProfile(p)));
            AddAct(Ui.Btn("Export this profile…", () => ExportProfiles(new List<Profile> { p }, "Export profile", "TRP3 - " + p.Label)));
            side.Children.Add(acts);
            AllProfiles();
        }

        // ================================================================== field widgets
        static void Mark(TemplatedControl c, bool changed)
        {
            c.BorderBrush = changed ? Ui.Changed : Ui.Normal;
            c.BorderThickness = new Thickness(changed ? 2 : 1);
        }

        Control TextField(string label, Func<string> get, Action<string> set, string orig, bool multi = false, int rows = 3, string hint = null, double width = 300)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 14, 10) };
            if (!double.IsNaN(width)) { sp.Width = width; sp.HorizontalAlignment = HorizontalAlignment.Left; }
            if (label != null) sp.Children.Add(Ui.Label(label));
            var tb = new TextBox { Text = get() ?? "" }.Name(label ?? "");
            if (multi)
            {
                tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.Wrap;
                tb.MinHeight = 20 * rows + 8; tb.MaxHeight = 400;
                ScrollViewer.SetVerticalScrollBarVisibility(tb, ScrollBarVisibility.Auto);
            }
            void MarkIt() { Mark(tb, orig != null && Norm(tb.Text) != orig); }
            MarkIt();
            tb.TextChanged += (s, e) => { set(Norm(tb.Text)); MarkIt(); Changed(false); };
            sp.Children.Add(tb);
            if (hint != null) sp.Children.Add(new TextBlock { Text = hint, Foreground = Ui.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            return sp;
        }
        static string Norm(string s) { return (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n'); }

        /// <summary>Icon field: preview, text box, picker. mode "name" stores the icon name, "id" the file ID.</summary>
        Control IconField(string value, string mode, Action<string> onChange, string orig = null, double boxWidth = 200)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var iv = new IconView(28) { Margin = new Thickness(0, 0, 6, 0) };
            var tb = new TextBox { Text = value ?? "", Width = boxWidth, VerticalAlignment = VerticalAlignment.Center }.Name("Icon");
            void Refresh(string v)
            {
                bool known = icons == null || string.IsNullOrEmpty(v) || icons.Exists(v);
                iv.Set(icons == null ? v : icons.NameOf(v), known);
                ToolTip.SetTip(tb, known ? (mode == "id" && icons != null ? icons.NameOf(v) : null) : "This icon is not in the " + (inst == null ? "game's" : inst.FlavorName) + " icon list");
                tb.Foreground = known ? Trp3Editor.Theme.Text : Ui.Err;
                Mark(tb, orig != null && v != orig);
            }
            Refresh(value);
            tb.TextChanged += (s, e) => { var v = (tb.Text ?? "").Trim(); onChange(v); Refresh(v); Changed(false); };
            row.Children.Add(iv);
            row.Children.Add(tb);
            var pick = Ui.Btn("Browse…", async () =>
            {
                var v = await IconPicker(mode, tb.Text);
                if (v != null) tb.Text = v;
            }, true);
            pick.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(pick);
            return row;
        }

        Control ColorField(string label, LNode n, string key, string orig, bool removeEmpty = false)
        {
            var sp = new StackPanel { Width = 300, Margin = new Thickness(0, 0, 14, 10), HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(Ui.Label(label));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var sw = new Border { Width = 24, Height = 24, BorderBrush = Trp3Editor.Theme.Line, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(3) };
            var tb = new TextBox { Text = n.GetStr(key) ?? "", Width = 90, VerticalAlignment = VerticalAlignment.Center }.Name(label);
            void Upd()
            {
                var v = (tb.Text ?? "").Trim().TrimStart('#');
                sw.Background = Regex.IsMatch(v, "^[0-9a-fA-F]{6}$") ? SafeBrush(v) : Brushes.Transparent;
                Mark(tb, v != (orig ?? ""));
            }
            Upd();
            tb.TextChanged += (s, e) =>
            {
                var v = (tb.Text ?? "").Trim().TrimStart('#');
                if (v == "" && removeEmpty) n.Remove(key); else n.SetStr(key, v);
                Upd(); Changed(false);
            };
            row.Children.Add(sw); row.Children.Add(tb);
            var pick = Ui.Btn("Pick…", async () =>
            {
                var c = await PickColor(tb.Text);
                if (c != null) tb.Text = c;
            }, true);
            pick.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(pick);
            sp.Children.Add(row);
            return sp;
        }

        /// <summary>A colour picker dialog. Returns a 6-digit hex colour, or null if cancelled.</summary>
        async Task<string> PickColor(string hex)
        {
            var w = Ui.Dialog("Pick a color");
            var sp = new StackPanel { Margin = new Thickness(14) };
            var cv = new ColorView { Width = 360, IsAlphaEnabled = false, IsAlphaVisible = false };
            var h = (hex ?? "").Trim().TrimStart('#');
            if (Regex.IsMatch(h, "^[0-9a-fA-F]{6}$")) cv.Color = Color.Parse("#" + h);
            sp.Children.Add(cv);
            string result = null;
            var ok = Ui.Primary(Ui.Btn("OK", () => { var c = cv.Color; result = c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); w.Close(); }));
            ok.IsDefault = true;
            var cancel = Ui.Btn("Cancel", () => w.Close()); cancel.IsCancel = true;
            var r = Ui.Row(cancel, ok); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(r);
            w.Content = sp;
            await Ui.Show(w, this);
            return result;
        }

        Control NumCombo(string label, LNode n, LNode o, string key, Dictionary<int, string> opts, Action after = null)
        {
            var sp = new StackPanel { Width = 300, Margin = new Thickness(0, 0, 14, 10), HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(Ui.Label(label));
            var cb = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }.Name(label);
            var v = n.GetNum(key);
            var vals = opts.Keys.ToList();
            if (v != null && !vals.Contains((int)v.Value)) vals.Add((int)v.Value);
            if (v == null) cb.Items.Add(new ComboBoxItem { Content = "(not set)", Tag = null, IsEnabled = false });
            foreach (var x in vals)
            {
                var it = new ComboBoxItem { Content = opts.TryGetValue(x, out var l) ? l : "value " + x, Tag = x };
                cb.Items.Add(it);
                if (v != null && x == (int)v.Value) cb.SelectedItem = it;
            }
            if (v == null) cb.SelectedIndex = 0;
            void MarkIt() { Mark(cb, n.GetNum(key) != o?.GetNum(key)); }
            MarkIt();
            cb.SelectionChanged += (s, e) =>
            {
                if (!(cb.SelectedItem is ComboBoxItem it) || it.Tag == null) return;
                n.SetNum(key, (int)it.Tag); MarkIt(); Changed(false);
                if (after != null) Dispatcher.UIThread.Post(after);
            };
            sp.Children.Add(cb);
            return sp;
        }

        static WrapPanel Wrap() { return new WrapPanel { Orientation = Orientation.Horizontal }; }

        static List<Button> Buttons(StackPanel row) { return row.Children.OfType<Button>().ToList(); }

        // ================================================================== tab: characteristics
        void TabChars(StackPanel body)
        {
            var p = cur; var b = p.B("characteristics"); var n = b.Node; var o = b.OrigNode;
            if (p.NameLine >= 0)
            {
                body.Children.Add(Ui.Card("Profile", out var c1));
                var w0 = Wrap();
                w0.Children.Add(TextField("Profile name", () => p.Name, v => { p.Name = v; }, p.IsNew ? null : p.OrigName));
                var useFn = Ui.Btn("Use first + last name", () => { p.Name = Trp.FullName(p); Changed(true); RefreshProfileLabels(); });
                useFn.VerticalAlignment = VerticalAlignment.Bottom; useFn.Margin = new Thickness(0, 0, 0, 10);
                w0.Children.Add(useFn);
                c1.Children.Add(w0);
            }

            body.Children.Add(Ui.Card("Characteristics", out var c2));
            var w = Wrap();
            foreach (var f in Trp.CharFields)
            {
                var k = f[0];
                w.Children.Add(TextField(f[1] + " · " + k, () => n.GetStr(k) ?? "", v => n.SetStr(k, v), o.GetStr(k) ?? ""));
            }
            w.Children.Add(ColorField("Eye color (hex) · EH", n, "EH", o.GetStr("EH")));
            w.Children.Add(ColorField("Name color (hex) · CH", n, "CH", o.GetStr("CH")));
            var icw = new StackPanel { Width = 300, Margin = new Thickness(0, 0, 14, 10) };
            icw.Children.Add(Ui.Label("Profile icon · IC"));
            icw.Children.Add(IconField(n.GetStr("IC"), "name", v => n.SetStr("IC", v), o.GetStr("IC")));
            w.Children.Add(icw);
            w.Children.Add(NumCombo("Relationship status · RS", n, o, "RS", new Dictionary<int, string> { { 0, "0 = Not specified" }, { 1, "1 = Single" }, { 2, "2 = Taken" }, { 3, "3 = Married" }, { 4, "4 = Divorced" }, { 5, "5 = Widowed" } }));
            c2.Children.Add(w);
            var known = new HashSet<string> { "MI", "PS", "v", "IC", "EH", "CH", "RS" };
            foreach (var f in Trp.CharFields) known.Add(f[0]);
            var extra = n.KeyedItems().Where(i => !(i.Key is string) || !known.Contains((string)i.Key)).Select(i => Convert.ToString(i.Key)).ToList();
            if (extra.Count > 0) c2.Children.Add(Ui.T("Other fields in this block (kept as they are): " + string.Join(", ", extra), 12, false, Ui.Muted));

            // additional information (MI)
            body.Children.Add(Ui.Card("Additional information", out var c3));
            var mi = n.Get("MI");
            var rows = mi == null ? new List<LItem>() : mi.ArrayItems();
            var widths = new[] { 70.0, 170, 310, 0, 120 };
            Grid NewGrid() { var g0 = new Grid(); foreach (var wd in widths) g0.ColumnDefinitions.Add(new ColumnDefinition { Width = wd == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(wd) }); return g0; }
            if (rows.Count == 0) c3.Children.Add(Ui.T("No additional information.", 0, false, Ui.Muted));
            else
            {
                var hg = NewGrid(); hg.Margin = new Thickness(0, 0, 0, 4);
                var heads = new[] { "Type ID", "Name", "Icon", "Value" };
                for (int i = 0; i < heads.Length; i++) { var t = Ui.Label(heads[i]); Grid.SetColumn(t, i); hg.Children.Add(t); }
                c3.Children.Add(hg);
            }
            for (int idx = 0; idx < rows.Count; idx++)
            {
                var it = rows[idx]; var e = it.Val; int i0 = idx;
                if (!e.IsTable) continue;
                var g = NewGrid(); g.Margin = new Thickness(0, 0, 0, 8);
                var id = new TextBox { Text = e.GetStr("ID") ?? "", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top }.Tip("Type ID (1 = custom)").Name("Type ID");
                id.TextChanged += (s, ev) =>
                {
                    var tx = (id.Text ?? "").Trim();
                    bool okId = Regex.IsMatch(tx, "^\\d{1,9}$") && long.TryParse(tx, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);
                    id.BorderBrush = okId ? Ui.Normal : Ui.Err; id.BorderThickness = new Thickness(okId ? 1 : 2);
                    ToolTip.SetTip(id, okId ? "Type ID (1 = custom)" : "Type a whole number (1 = custom). This value is not saved until it is valid.");
                    if (okId) { e.SetNum("ID", double.Parse(tx, System.Globalization.CultureInfo.InvariantCulture)); Changed(false); }
                };
                var na = new TextBox { Text = e.GetStr("NA") ?? "", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top }.Tip("Name").Name("Name");
                na.TextChanged += (s, ev) => { e.SetStr("NA", na.Text ?? ""); Changed(false); };
                var icf = IconField(e.GetStr("IC"), "name", v => e.SetStr("IC", v), null, 175);
                icf.Margin = new Thickness(0, 0, 6, 0); icf.VerticalAlignment = VerticalAlignment.Top;
                var va = new TextBox { Text = e.GetStr("VA") ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 40, Margin = new Thickness(0, 0, 6, 0) }.Tip("Value").Name("Value");
                va.TextChanged += (s, ev) => { e.SetStr("VA", Norm(va.Text)); Changed(false); };
                void Move(int d)
                {
                    var all = mi.Items; int a = all.IndexOf(it), z = all.IndexOf(rows[i0 + d]);
                    var t = all[a]; all[a] = all[z]; all[z] = t; Changed(true);
                }
                var btns = Ui.Row(Ui.Btn("↑", () => Move(-1), true).Tip("Move up"), Ui.Btn("↓", () => Move(1), true).Tip("Move down"), Ui.Btn("✕", () => { mi.Items.Remove(it); Changed(true); }, true).Tip("Remove"));
                Buttons(btns)[0].IsEnabled = i0 > 0; Buttons(btns)[1].IsEnabled = i0 < rows.Count - 1;
                btns.VerticalAlignment = VerticalAlignment.Top;
                var cols = new Control[] { id, na, icf, va, btns };
                for (int ci = 0; ci < cols.Length; ci++) { Grid.SetColumn(cols[ci], ci); g.Children.Add(cols[ci]); }
                c3.Children.Add(g);
            }
            var presets = new[] {
                new object[] { "Custom", 1, "", "inv_misc_questionmark" },
                new object[] { "Motto", 4, "Motto", "inv_inscription_scrollofwisdom_01" },
                new object[] { "Pronouns", 7, "Pronouns", "vas_namechange" },
            };
            var addRow = Ui.Row(new TextBlock { Text = "Add:", Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            foreach (var pr in presets)
            {
                var pr0 = pr;
                addRow.Children.Add(Ui.Btn((string)pr0[0], () =>
                {
                    if (mi == null) { mi = LNode.Table(); n.Set("MI", mi); }
                    mi.Items.Add(new LItem { Val = LNode.Make("ID", (int)pr0[1], "NA", (string)pr0[2], "IC", (string)pr0[3], "VA", "") });
                    Changed(true);
                }, true));
            }
            c3.Children.Add(addRow);
        }

        // ================================================================== tab: traits
        void TabTraits(StackPanel body)
        {
            var p = cur; var n = p.Chars;
            var ps = n.Get("PS");
            var rows = ps == null ? new List<LItem>() : ps.ArrayItems().Where(i => i.Val.IsTable).ToList();
            body.Children.Add(Ui.Card("Personality traits (" + rows.Count + ")", out var c));
            c.Children.Add(Ui.T("The value (V2, 0 to 20) is the number of points on the LEFT trait. Move the slider towards the trait that dominates.", 12.5, false, Ui.Muted));
            for (int idx = 0; idx < rows.Count; idx++)
            {
                var it = rows[idx]; var e = it.Val; int i0 = idx;
                var t = Trp.TraitOf(e);
                var custom = e.GetNum("ID") == null;
                var card = Ui.Card(null, out var bx);
                card.Background = Trp3Editor.Theme.Panel; card.Margin = new Thickness(0, 8, 0, 0);
                var cb = new ComboBox { Width = 320, Margin = new Thickness(8, 0, 8, 0) }.Name("Trait " + (i0 + 1));
                foreach (var kv in Trp.Builtin) cb.Items.Add(new ComboBoxItem { Content = kv.Value.Left + " / " + kv.Value.Right, Tag = "b:" + kv.Key });
                cb.Items.Add(new ComboBoxItem { Content = "Custom (your own names and icons)", Tag = "c" });
                var key = custom ? "c" : "b:" + (int)e.GetNum("ID").Value;
                foreach (var ci in cb.Items.OfType<ComboBoxItem>()) if ((string)ci.Tag == key) cb.SelectedItem = ci;
                cb.SelectionChanged += (s, ev) =>
                {
                    if (!(cb.SelectedItem is ComboBoxItem sel)) return;
                    var tag = (string)sel.Tag;
                    double v2 = e.GetNum("V2") ?? 10;
                    it.Val = tag.StartsWith("b:")
                        ? LNode.Make("ID", double.Parse(tag.Substring(2)), "V2", v2)
                        : LNode.Make("LT", t.Left, "LI", t.LeftIcon ?? "", "RT", t.Right, "RI", t.RightIcon ?? "", "V2", v2);
                    UpdateDirty(); Dispatcher.UIThread.Post(() => Changed(true));   // redraw after the list has finished selecting
                };
                void Move(int d)
                {
                    var all = ps.Items; int a = all.IndexOf(it), z = all.IndexOf(rows[i0 + d]);
                    var tmp = all[a]; all[a] = all[z]; all[z] = tmp; Changed(true);
                }
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var btns = Ui.Row(Ui.Btn("↑", () => Move(-1), true).Tip("Move up"), Ui.Btn("↓", () => Move(1), true).Tip("Move down"), Ui.Btn("Remove", () => { ps.Items.Remove(it); Changed(true); }, true));
                Buttons(btns)[0].IsEnabled = i0 > 0; Buttons(btns)[1].IsEnabled = i0 < rows.Count - 1;
                DockPanel.SetDock(btns, Dock.Right); head.Children.Add(btns);
                head.Children.Add(Ui.Row(new TextBlock { Text = "#" + (i0 + 1), FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }, cb));
                bx.Children.Add(head);

                double v0 = e.GetNum("V2") ?? 10;
                var g = new Grid();
                foreach (var wd in new[] { 34.0, 130, 0, 130, 34 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = wd == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(wd) });
                IconView Icv(string x) { var v = new IconView(28); bool k = icons == null || icons.Exists(x); v.Set(icons == null ? x : icons.NameOf(x), k); return v; }
                var sl = new Slider { Minimum = 0, Maximum = 20, TickFrequency = 1, IsSnapToTickEnabled = true, TickPlacement = TickPlacement.BottomRight, Value = 20 - v0, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }.Name("Trait " + (i0 + 1) + " value");
                var val = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Foreground = Ui.Muted, FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0) };
                void ShowVal() { var v2 = 20 - (int)Math.Round(sl.Value); val.Text = t.Left + " " + v2 + "  ·  " + (20 - v2) + " " + t.Right; }
                ShowVal();
                sl.PropertyChanged += (s, ev) =>
                {
                    if (ev.Property != RangeBase.ValueProperty) return;
                    int v2 = 20 - (int)Math.Round(sl.Value);
                    if ((int)(e.GetNum("V2") ?? -1) == v2) return;
                    e.SetNum("V2", v2); ShowVal(); Changed(false);
                };
                var els = new Control[] { Icv(t.LeftIcon), new TextBlock { Text = t.Left, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }, sl, new TextBlock { Text = t.Right, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }, Icv(t.RightIcon) };
                for (int ci = 0; ci < els.Length; ci++) { Grid.SetColumn(els[ci], ci); g.Children.Add(els[ci]); }
                bx.Children.Add(g);
                bx.Children.Add(val);
                if (custom)
                {
                    var w = Wrap(); w.Margin = new Thickness(0, 8, 0, 0);
                    w.Children.Add(TextField("Left trait", () => e.GetStr("LT") ?? "", v => e.SetStr("LT", v), null, width: 220));
                    var li = new StackPanel { Margin = new Thickness(0, 0, 14, 10) }; li.Children.Add(Ui.Label("Left icon (file ID)")); li.Children.Add(IconField(e.GetStr("LI"), "id", v => e.SetStr("LI", v)));
                    w.Children.Add(li);
                    w.Children.Add(TextField("Right trait", () => e.GetStr("RT") ?? "", v => e.SetStr("RT", v), null, width: 220));
                    var ri = new StackPanel { Margin = new Thickness(0, 0, 14, 10) }; ri.Children.Add(Ui.Label("Right icon (file ID)")); ri.Children.Add(IconField(e.GetStr("RI"), "id", v => e.SetStr("RI", v)));
                    w.Children.Add(ri);
                    bx.Children.Add(w);
                    var rf = Ui.Btn("Refresh preview", () => Changed(true), true); rf.HorizontalAlignment = HorizontalAlignment.Left;
                    bx.Children.Add(rf);
                }
                c.Children.Add(card);
            }
            var add = Ui.Btn("+ Add trait", () =>
            {
                if (ps == null) { ps = LNode.Table(); n.Set("PS", ps); }
                ps.Items.Add(new LItem { Val = LNode.Make("ID", 1, "V2", 10) });
                Changed(true);
            });
            add.Margin = new Thickness(0, 10, 0, 0); add.HorizontalAlignment = HorizontalAlignment.Left;
            c.Children.Add(add);
        }

        // ================================================================== tab: character
        void TabCharacter(StackPanel body)
        {
            var p = cur; var b = p.B("character"); var n = b.Node; var o = b.OrigNode;
            body.Children.Add(Ui.Card("Character status", out var c));
            var w = Wrap();
            w.Children.Add(NumCombo("Walk-up friendly · WU", n, o, "WU", new Dictionary<int, string> { { 2, "2 = Yes" }, { 1, "1 = No" } }));
            w.Children.Add(NumCombo("Roleplay status · RP", n, o, "RP", new Dictionary<int, string> { { 1, "1 = In character" }, { 2, "2 = Out of character" } }));
            c.Children.Add(w);
            c.Children.Add(TextField("Currently · CU", () => n.GetStr("CU") ?? "", v => n.SetStr("CU", v), o.GetStr("CU") ?? "", true, 3, null, double.NaN));
            c.Children.Add(TextField("OOC information · CO", () => n.GetStr("CO") ?? "", v => n.SetStr("CO", v), o.GetStr("CO") ?? "", true, 7, null, double.NaN));
        }

        // ================================================================== tab: glances
        // Roleplay style (misc.ST): the values are Total RP 3's own and are sent to other players as they are
        static readonly string[][] StyleFields = {
            new[] { "2", "Accept character injury", "Is this player comfortable with their character getting injured?" },
            new[] { "3", "Accept character death", "Is this player comfortable with their character dying?" },
            new[] { "4", "Accept character romance", "Is this player comfortable with their character being romanced?" },
            new[] { "7", "Accept criminal activity", "Is this player comfortable with their character being subjected to criminal activity, such as being mugged?" },
            new[] { "8", "Accept loss of control", "Is this player comfortable with their character being temporarily imprisoned or mind controlled?" },
            new[] { "6", "Guild membership", "The roleplay status of this player's membership in their guild." },
        };
        static readonly int[] StyleOrder = { 0, 2, 3, 1 };
        static readonly Dictionary<int, string> StyleValues = new Dictionary<int, string> { { 0, "Do not show" }, { 2, "No" }, { 3, "With player permission" }, { 1, "Yes" } };
        static readonly int[] GuildOrder = { 0, 2, 1 };
        static readonly Dictionary<int, string> GuildValues = new Dictionary<int, string> { { 0, "Do not show" }, { 2, "OOC membership" }, { 1, "IC membership" } };

        void TabGlance(StackPanel body)
        {
            var p = cur; var b = p.B("misc"); var n = b.Node; var o = b.OrigNode;

            body.Children.Add(Ui.Card("Roleplay style", out var sc));
            sc.Children.Add(Ui.T("Shown to other players on your profile's Miscellaneous page. \"Do not show\" hides the line.", 12.5, false, Ui.Muted));
            var g = new Grid { Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
            var ost = o.Get("ST");
            for (int i = 0; i < StyleFields.Length; i++)
            {
                var f = StyleFields[i]; var key = f[0]; bool guild = key == "6";
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lab = new TextBlock { Text = f[1], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6) }.Tip(f[2]);
                var cb = new ComboBox { Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch }.Tip(f[2]).Name(f[1]);
                var st0 = n.Get("ST");
                double? v = st0?.GetNum(key);
                double? ov = ost?.GetNum(key);
                var order = guild ? GuildOrder : StyleOrder; var names = guild ? GuildValues : StyleValues;
                var vals = order.ToList();
                if (v != null && !vals.Contains((int)v.Value)) vals.Add((int)v.Value);
                foreach (var x in vals)
                {
                    var it = new ComboBoxItem { Content = names.TryGetValue(x, out var l) ? l : "value " + x, Tag = x };
                    cb.Items.Add(it);
                    if ((int)(v ?? 0) == x) cb.SelectedItem = it;
                }
                void MarkIt()
                {
                    var now = n.Get("ST")?.GetNum(key);
                    Mark(cb, (now ?? 0) != (ov ?? 0));
                }
                MarkIt();
                cb.SelectionChanged += (s, e) =>
                {
                    if (!(cb.SelectedItem is ComboBoxItem it)) return;
                    var st = n.Get("ST");
                    if (st == null || !st.IsTable) { st = LNode.Table(); n.Set("ST", st); }
                    if ((int)it.Tag == (int)(st.GetNum(key) ?? -1)) return;
                    if (st.GetNum(key) == null && (int)it.Tag == 0 && ov == null) return;   // nothing to write
                    st.SetNum(key, (int)it.Tag); MarkIt(); Changed(false);
                };
                Grid.SetRow(lab, i); Grid.SetRow(cb, i); Grid.SetColumn(cb, 1);
                g.Children.Add(lab); g.Children.Add(cb);
            }
            sc.Children.Add(g);

            GlanceEditor(body, n.Get("PE"), o.Get("PE"), () =>
            {
                var pe = n.Get("PE");
                if (pe == null) { pe = LNode.Table(); n.Set("PE", pe); }
                return pe;
            });
        }

        /// <summary>The five "At first glance" slots. pe may be null; ensure creates it.</summary>
        void GlanceEditor(StackPanel body, LNode pe, LNode ope, Func<LNode> ensure)
        {
            var keys = new List<string> { "1", "2", "3", "4", "5" };
            if (pe != null) foreach (var it in pe.KeyedItems().Where(i => i.Val.IsTable)) { var k = Convert.ToString(it.Key); if (!keys.Contains(k)) keys.Add(k); }
            int active = pe == null ? 0 : pe.KeyedItems().Count(i => i.Val.IsTable && i.Val.GetBool("AC") == true);
            var head = Ui.T("At first glance · active slots: " + active + " of 5.", 0, false, Ui.Muted); head.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(head);
            foreach (var k in keys)
            {
                var k0 = k;
                var e = pe?.Get(k);
                var oe = ope?.Get(k);
                var card = Ui.Card("Glance " + k, out var c); card.Margin = new Thickness(0, 8, 0, 0);
                body.Children.Add(card);
                if (e == null || !e.IsTable)
                {
                    var bt = Ui.Btn("Create this slot", () =>
                    {
                        ensure().Set(k0, LNode.Make("AC", true, "TI", "", "IC", "inv_misc_questionmark", "TX", ""));
                        Changed(true);
                    }, true);
                    bt.HorizontalAlignment = HorizontalAlignment.Left;
                    c.Children.Add(bt);
                    continue;
                }
                var ac = new CheckBox { Content = "Active", IsChecked = e.GetBool("AC") == true, Margin = new Thickness(0, 0, 0, 8) }.Name("Glance " + k + " active");
                ac.IsCheckedChanged += (s, ev) => { e.SetBool("AC", ac.IsChecked == true); Changed(false); };
                c.Children.Add(ac);
                c.Children.Add(Ui.Label("Icon"));
                var icf = IconField(e.GetStr("IC"), "name", v => e.SetStr("IC", v), oe?.GetStr("IC"));
                icf.Margin = new Thickness(0, 0, 0, 8);
                c.Children.Add(icf);
                c.Children.Add(TextField("Title", () => e.GetStr("TI") ?? "", v => e.SetStr("TI", v), oe == null ? null : (oe.GetStr("TI") ?? ""), false, 1, null, 420));
                c.Children.Add(TextField("Text", () => e.GetStr("TX") ?? "", v => e.SetStr("TX", v), oe == null ? null : (oe.GetStr("TX") ?? ""), true, 3, null, double.NaN));
                var del = Ui.Btn("Delete slot", async () => { if (await Ui.Confirm(this, "Delete glance " + k0 + "?")) { pe.Remove(k0); Changed(true); } }, true);
                del.HorizontalAlignment = HorizontalAlignment.Left;
                c.Children.Add(del);
            }
        }

        // ================================================================== tab: notes
        /// <summary>Names of the profiles other players sent you, read (never written) from totalRP3_Data.lua.</summary>
        Dictionary<string, string> Register()
        {
            if (inst == null) return new Dictionary<string, string>();
            if (registerCache.TryGetValue(inst.Key, out var r)) return r;
            r = new Dictionary<string, string>();
            registerCache[inst.Key] = r;
            try
            {
                var path = Fs.Child(Path.GetDirectoryName(inst.SvFile), "totalRP3_Data.lua", false);
                if (path == null) return r;
                var L = File.ReadAllLines(path, new System.Text.UTF8Encoding(false));
                int rs = Array.IndexOf(L, "TRP3_Register = {");
                if (rs < 0) return r;
                int re = Lua.BlockEnd(L, rs);
                var hdr = new Regex("^\\[\"(.+)\"\\] = \\{$");
                int ps = Lua.FindChild(L, rs, re, "[\"profiles\"] = {", null);
                if (ps >= 0)
                {
                    int pe = Lua.BlockEnd(L, ps);
                    for (int i = ps + 1; i < pe; i++)
                    {
                        if (!L[i].EndsWith("{", StringComparison.Ordinal)) continue;
                        int e = Lua.BlockEnd(L, i);
                        var m = hdr.Match(L[i]);
                        if (m.Success)
                        {
                            int ch = Lua.FindChild(L, i, e, "[\"characteristics\"] = {", null);
                            if (ch >= 0)
                            {
                                int che = Lua.BlockEnd(L, ch);
                                string Get(string k)
                                {
                                    var pfx = "[\"" + k + "\"] = ";
                                    int x = Lua.FindChild(L, ch, che, null, pfx);
                                    if (x < 0) return "";
                                    var raw = L[x].Substring(pfx.Length, L[x].Length - pfx.Length - 1);
                                    try { return raw.StartsWith("\"", StringComparison.Ordinal) ? Lua.Decode(raw) : ""; } catch { return ""; }
                                }
                                var name = Regex.Replace((Trp.StripNick(Get("FN")) + " " + Get("LN")).Trim(), "\\|c[0-9a-fA-F]{8}|\\|r", "");
                                if (name != "") r[m.Groups[1].Value] = name;
                            }
                        }
                        i = e;
                    }
                }
            }
            catch { }
            return r;
        }

        string TargetName(string id)
        {
            var own = file?.Profiles.FirstOrDefault(p => p.Id == id);
            if (own != null) return own.Label + " (your profile)";
            if (Register().TryGetValue(id, out var n)) return n;
            return "Unknown profile";
        }

        /// <summary>One list of notes: profile ID → text. block is a "notes" block (of a profile, or TRP3_Notes).</summary>
        void NoteList(StackPanel c, Block b)
        {
            var n = b.Node; var o = b.OrigNode;
            var rows = n.KeyedItems().Where(i => i.Val.Kind == LKind.Str).ToList();
            if (rows.Count == 0) c.Children.Add(Ui.T("No notes.", 0, false, Ui.Muted));
            foreach (var it in rows)
            {
                var id = Convert.ToString(it.Key, System.Globalization.CultureInfo.InvariantCulture);
                var id0 = id;
                var head = new DockPanel { Margin = new Thickness(0, 8, 0, 2) };
                var rm = Ui.Btn("Remove", async () => { if (await Ui.Confirm(this, "Remove the note about " + TargetName(id0) + "?")) { n.Remove(id0); Changed(true); } }, true);
                DockPanel.SetDock(rm, Dock.Right); head.Children.Add(rm);
                var t = Ui.Rich(); t.VerticalAlignment = VerticalAlignment.Center;
                Ui.Add(t, TargetName(id), null, true);
                Ui.Add(t, "   " + id, Ui.Muted, false, 12);
                head.Children.Add(t);
                c.Children.Add(head);
                var tf = (StackPanel)TextField(null, () => n.GetStr(id0) ?? "", v => n.SetStr(id0, v), o.GetStr(id0), true, 3, null, double.NaN);
                ((Control)tf.Children[0]).Name("Note about " + TargetName(id));
                c.Children.Add(tf);
            }
            // add a note about one of your profiles or a profile you have met in game
            var known = new HashSet<string>(rows.Select(i => Convert.ToString(i.Key, System.Globalization.CultureInfo.InvariantCulture)));
            var targets = new List<KeyValuePair<string, string>>();
            foreach (var p in file.Profiles.Where(p => !p.IsNew && !p.Deleted && !known.Contains(p.Id)).OrderBy(p => p.Label, StringComparer.CurrentCultureIgnoreCase))
                targets.Add(new KeyValuePair<string, string>(p.Id, p.Label + " (your profile)"));
            foreach (var kv in Register().Where(x => !known.Contains(x.Key) && !file.Profiles.Any(p => p.Id == x.Key)).OrderBy(x => x.Value, StringComparer.CurrentCultureIgnoreCase))
                targets.Add(new KeyValuePair<string, string>(kv.Key, kv.Value));
            var cb = new ComboBox { Width = 360, IsTextSearchEnabled = true, PlaceholderText = "Choose a profile…" }.Tip("Your profiles first, then the players Total RP 3 has met").Name("Note about");
            foreach (var x in targets) cb.Items.Add(new ComboBoxItem { Content = x.Value, Tag = x.Key }.Tip(x.Key));
            var add = Ui.Btn("Add note", async () =>
            {
                if (!(cb.SelectedItem is ComboBoxItem it)) { await Ui.Alert(this, "Choose a profile from the list first."); return; }
                n.SetStr((string)it.Tag, "");
                Changed(true);
            }, true);
            add.Margin = new Thickness(6, 0, 0, 0);
            var row = Ui.Row(new TextBlock { Text = "Add a note about:", Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }, cb, add);
            row.Margin = new Thickness(0, 12, 0, 0);
            c.Children.Add(row);
        }

        void TabNotes(StackPanel body)
        {
            var p = cur;
            body.Children.Add(Ui.T("Private notes: they are never sent to other players. Notes left empty are removed when you save.", 12.5, false, Ui.Muted));
            var b = p.B("notes");
            var card1 = Ui.Card("Notes of the profile \"" + p.Label + "\"", out var c1); card1.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(card1);
            c1.Children.Add(Ui.T("In game you see these notes while this profile is active. The note about this profile itself is the one on your own Notes tab.", 12.5, false, Ui.Muted));
            if (b == null) c1.Children.Add(Ui.T("This profile has no notes table.", 0, false, Ui.Warn));
            else if (b.Err != "") c1.Children.Add(Ui.T("The notes cannot be edited: " + b.Err, 0, false, Ui.Err));
            else NoteList(c1, b);

            var card2 = Ui.Card("Account-wide notes", out var c2); card2.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(card2);
            c2.Children.Add(Ui.T("Shared by all your profiles in " + inst.FlavorName + " (" + inst.Account + ").", 12.5, false, Ui.Muted));
            var an = file.AccountNotes;
            if (an == null) c2.Children.Add(Ui.T("This file has no account notes table yet: log in once with Total RP 3, then come back.", 0, false, Ui.Warn));
            else if (an.B("notes").Err != "") c2.Children.Add(Ui.T("The account notes cannot be edited: " + an.B("notes").Err, 0, false, Ui.Err));
            else
            {
                NoteList(c2, an.B("notes"));
                if (an.Dirty)
                {
                    var undo = Ui.Btn("Discard changes to the account notes", () => { an.Reset(); Changed(true); }, true);
                    undo.HorizontalAlignment = HorizontalAlignment.Left; undo.Margin = new Thickness(0, 10, 0, 0);
                    c2.Children.Add(undo);
                }
            }
        }

        // ================================================================== companion tabs
        Control CompTabProfile()
        {
            var p = cur; var b = p.B("data"); var d = b.Node; var od = b.OrigNode;
            aboutFocus = null;
            var body = new StackPanel { Margin = new Thickness(2, 10, 12, 20) };
            void SetOpt(string k, string v) { if (v.Trim() == "") d.Remove(k); else d.SetStr(k, v); }

            body.Children.Add(Ui.Card("Companion profile", out var c1));
            var w1 = Wrap();
            w1.Children.Add(TextField("Profile name (only you see it)", () => p.Name, v => { p.Name = v; }, p.IsNew ? null : p.OrigName));
            c1.Children.Add(w1);

            body.Children.Add(Ui.Card("Names and titles", out var c2));
            var w2 = Wrap();
            w2.Children.Add(TextField("Name · NA", () => d.GetStr("NA") ?? "", v => SetOpt("NA", v), od.GetStr("NA") ?? ""));
            w2.Children.Add(TextField("Title · TI", () => d.GetStr("TI") ?? "", v => SetOpt("TI", v), od.GetStr("TI") ?? ""));
            w2.Children.Add(ColorField("Name color (hex) · NH", d, "NH", od.GetStr("NH"), true));
            var icw = new StackPanel { Width = 300, Margin = new Thickness(0, 0, 14, 10) };
            icw.Children.Add(Ui.Label("Icon · IC"));
            icw.Children.Add(IconField(d.GetStr("IC"), "name", v => d.SetStr("IC", v), od.GetStr("IC")));
            w2.Children.Add(icw);
            c2.Children.Add(w2);

            body.Children.Add(Ui.Card("About", out var c3));
            c3.Children.Add(BgField("Page background · BK", d.GetNum("BK"), od.GetNum("BK"), v => d.SetNum("BK", v), 340));
            c3.Children.Add(AboutToolbar(p));
            c3.Children.Add(MarkupBox(() => d.GetStr("TX") ?? "", v => SetOpt("TX", v), od.GetStr("TX") ?? "", 380, "Companion description"));
            return Scroll(body);
        }

        // How Total RP 3 stores links (TRP3_Companions.player[profile].links): companion ID → type.
        //   MOUNT      → the mount's spell ID, as text ("32235")
        //   BATTLE_PET → the battle pet's name: its custom name, or the species name
        //   PET        → the hunter / warlock pet's name
        static readonly string[][] LinkTypes = {
            new[] { "MOUNT", "Mount", "Mount spell ID",
                "The number of the mount's spell, not its item or its mount journal number. On Wowhead, open the mount's spell: the number comes after \"spell=\" in the address (Golden Gryphon: 32235)." },
            new[] { "BATTLE_PET", "Battle pet", "Battle pet name",
                "The name shown in your Pet Journal: the name you gave it, or the species name if you never renamed it (e.g. Astral Emperor's Serpentling). Capitals, accents and apostrophes count." },
            new[] { "PET", "Pet (hunter, warlock…)", "Pet name",
                "Your hunter's or warlock's pet, by its name exactly as shown in game. Rename the pet first: a pet that still has its family name (\"Wolf\") shares the profile with every pet of that name." },
        };

        static string LinkTypeName(string t)
        {
            if (t == "MOUNT") return "Mount";
            if (t == "BATTLE_PET") return "Battle pet";
            if (t == "PET") return "Pet";
            return t;
        }

        /// <summary>The companion profile a companion ID is linked to (other than except), or null.</summary>
        Profile LinkedElsewhere(string id, Profile except)
        {
            return file.Companions.FirstOrDefault(q => q != except && !q.Deleted && q.Links != null && q.Links.Get(id) != null);
        }

        void CompTabLinks(StackPanel body)
        {
            var p = cur; var b = p.B("links");
            body.Children.Add(Ui.Card("Linked companions", out var c));
            c.Children.Add(Ui.T("Total RP 3 shows this profile for the companions linked to it, on every character of the account: a mount's profile appears on you while you ride it, a pet's or battle pet's on the pet itself. Each companion can be linked to one profile only.", 12.5, false, Ui.Muted));
            if (b == null || b.Node == null) { c.Children.Add(Ui.T("The links of this profile cannot be edited" + (b != null && b.Err != "" ? ": " + b.Err : "."), 0, false, Ui.Err)); return; }
            var n = b.Node; var o = b.OrigNode;
            var links = n.KeyedItems();
            if (links.Count == 0) c.Children.Add(Ui.T("No companion is linked to this profile.", 0, false, Ui.Muted));
            var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            int row = 0;
            foreach (var it in links)
            {
                var id = Convert.ToString(it.Key, System.Globalization.CultureInfo.InvariantCulture);
                var type = it.Val.Kind == LKind.Str ? it.Val.S : it.Val.Raw;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bool isNew = o.Get(id) == null;
                var t1 = new TextBlock { Text = LinkTypeName(type), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
                var t2 = Ui.Rich(); t2.VerticalAlignment = VerticalAlignment.Center; t2.Margin = new Thickness(0, 4, 8, 4);
                Ui.Add(t2, type == "MOUNT" ? "spell " + id : id);
                if (isNew) Ui.Add(t2, "   (new, not saved)", Ui.Changed);
                var other = LinkedElsewhere(id, p);
                if (other != null) Ui.Add(t2, "   also linked to \"" + other.Label + "\": Total RP 3 will use only one of them", Ui.Warn);
                if (type == "MOUNT" && !Regex.IsMatch(id, "^[0-9]+$")) Ui.Add(t2, "   not a spell number: this link does nothing", Ui.Err);
                t2.Name(LinkTypeName(type) + " " + id + (isNew ? " (new)" : ""));
                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (type == "MOUNT" && Regex.IsMatch(id, "^[0-9]+$"))
                    btns.Children.Add(Ui.Btn("Wowhead", () => Ui.OpenUrl(this, "https://www.wowhead.com/spell=" + id), true)
                        .Tip("Opens the spell's page on wowhead.com in your browser, to see which mount it is"));
                btns.Children.Add(Ui.Btn("Unlink", () => { n.Remove(id); Changed(true); RefreshProfileLabels(); }, true).Name("Unlink " + id));
                Grid.SetRow(t1, row); Grid.SetRow(t2, row); Grid.SetColumn(t2, 1); Grid.SetRow(btns, row); Grid.SetColumn(btns, 2);
                grid.Children.Add(t1); grid.Children.Add(t2); grid.Children.Add(btns);
                row++;
            }
            if (row > 0) c.Children.Add(grid);
            var removed = o.KeyedItems().Select(i => Convert.ToString(i.Key, System.Globalization.CultureInfo.InvariantCulture)).Where(id => n.Get(id) == null).ToList();
            if (removed.Count > 0) c.Children.Add(Ui.T("Unlinked when you save: " + string.Join(", ", removed), 12.5, false, Ui.Changed));

            var card = Ui.Card("Link a companion", out var a); card.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(card);
            var warn = Ui.Rich(); warn.Margin = new Thickness(0, 0, 0, 8);
            Ui.Add(warn, "Type the value exactly. ", Ui.Warn, true);
            Ui.Add(warn, "The editor cannot see your pets and mounts: a wrong name or number is saved anyway, and in game simply nothing happens. In game, Total RP 3 lets you pick from a list instead: Companions profiles → a profile's menu → Link to…");
            a.Children.Add(warn);
            var w = Wrap();
            var tsp = new StackPanel { Width = 220, Margin = new Thickness(0, 0, 14, 10) };
            tsp.Children.Add(Ui.Label("Type"));
            var type0 = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }.Name("Companion type");
            foreach (var lt in LinkTypes) type0.Items.Add(new ComboBoxItem { Content = lt[1], Tag = lt });
            type0.SelectedIndex = 0;
            tsp.Children.Add(type0);
            w.Children.Add(tsp);
            var vsp = new StackPanel { Width = 300, Margin = new Thickness(0, 0, 14, 10) };
            var vlab = Ui.Label(LinkTypes[0][2]);
            vsp.Children.Add(vlab);
            var val = new TextBox().Name("Companion ID or name");
            vsp.Children.Add(val);
            w.Children.Add(vsp);
            var go = Ui.Btn("Link", null);
            go.VerticalAlignment = VerticalAlignment.Bottom; go.Margin = new Thickness(0, 0, 0, 10);
            w.Children.Add(go);
            a.Children.Add(w);
            var hint = Ui.T(LinkTypes[0][3], 12.5, false, Ui.Muted);
            a.Children.Add(hint);
            var err = Ui.T("", 12.5, false, Ui.Err);
            a.Children.Add(err);
            type0.SelectionChanged += (s, e) => { var lt = (string[])((ComboBoxItem)type0.SelectedItem).Tag; vlab.Text = lt[2]; hint.Text = lt[3]; err.Text = ""; };
            async void Link()
            {
                var lt = (string[])((ComboBoxItem)type0.SelectedItem).Tag;
                var v = (val.Text ?? "").Trim();
                err.Text = "";
                if (v == "") { err.Text = "Type the " + lt[2].ToLowerInvariant() + "."; return; }
                if (lt[0] == "MOUNT")
                {
                    var m = Regex.Match(v, "spell[=/](\\d+)");   // a pasted Wowhead address
                    if (m.Success) v = m.Groups[1].Value;
                    if (!Regex.IsMatch(v, "^[1-9][0-9]{0,9}$")) { err.Text = "A mount spell ID is a whole number, e.g. 32235 (the number after \"spell=\" in Wowhead's address)."; return; }
                }
                else if (v.Length > 60) { err.Text = "That name is too long for a pet name."; return; }
                if (n.Get(v) != null) { err.Text = "Already linked to this profile."; return; }
                var other = LinkedElsewhere(v, p);
                if (other != null && !await Ui.Confirm(this, "\"" + v + "\" is linked to the companion profile \"" + other.Label + "\".\n\nA companion can have one profile only: move it to \"" + p.Label + "\"?", "Move the link")) return;
                if (other != null) other.Links.Remove(v);
                n.SetStr(v, lt[0]);
                Changed(true); RefreshProfileLabels();
            }
            go.Click += (s, e) => Link();
            val.KeyDown += (s, e) => { if (e.Key == Key.Enter) Link(); };
        }

        // ================================================================== tab: about
        static readonly Dictionary<int, string> TemplateNames = new Dictionary<int, string> {
            { 1, "1 = Free text" }, { 2, "2 = Blocks (each with icon and background)" }, { 3, "3 = Appearance, personality, history" } };

        Control TabAbout()
        {
            var p = cur; var b = p.B("about"); var n = b.Node; var o = b.OrigNode;
            aboutFocus = null;
            var te = (int)(n.GetNum("TE") ?? 1);
            var dock = new DockPanel { Margin = new Thickness(2, 10, 12, 6) };

            var set = Ui.Card(null, out var sc); set.Margin = new Thickness(0, 0, 0, 8);
            var w = Wrap();
            w.Children.Add(NumCombo("Template · TE", n, o, "TE", TemplateNames, () => RenderTab()));
            w.Children.Add(BgField("Page background · BK", n.GetNum("BK"), o.GetNum("BK"), v => n.SetNum("BK", v), 340));
            sc.Children.Add(w);
            sc.Children.Add(Ui.T("Only the selected template is shown in game. The text of the other templates stays in the file and comes back if you select them again.", 12, false, Ui.Muted));
            DockPanel.SetDock(set, Dock.Top); dock.Children.Add(set);

            var tb = AboutToolbar(p);
            DockPanel.SetDock(tb, Dock.Top); dock.Children.Add(tb);

            if (te == 1)
            {
                var ot1 = o.Get("T1");
                dock.Children.Add(MarkupBox(
                    () => n.Get("T1")?.GetStr("TX") ?? "",
                    v => { var t1 = n.Get("T1"); if (t1 == null) { t1 = LNode.Table(); n.Set("T1", t1); } t1.SetStr("TX", v); },
                    ot1?.GetStr("TX") ?? "", double.NaN, "About text"));
                return dock;
            }
            var body = new StackPanel();
            if (te == 2) AboutBlocks(body, n, o);
            else if (te == 3) AboutSections(body, n, o);
            else body.Children.Add(Ui.T("Template " + te + " is not known to this editor: choose 1, 2 or 3.", 0, false, Ui.Warn));
            dock.Children.Add(Scroll(body));
            return dock;
        }

        /// <summary>Template 2: a list of blocks, each with text, icon (IC) and background (BK).</summary>
        void AboutBlocks(StackPanel body, LNode n, LNode o)
        {
            var t2 = n.Get("T2"); var ot2 = o.Get("T2");
            var rows = t2 == null ? new List<LItem>() : t2.ArrayItems().Where(i => i.Val.IsTable).ToList();
            var orows = ot2 == null ? new List<LItem>() : ot2.ArrayItems().Where(i => i.Val.IsTable).ToList();
            if (rows.Count == 0) body.Children.Add(Ui.T("No blocks yet. Add the first one below.", 0, false, Ui.Muted));
            for (int idx = 0; idx < rows.Count; idx++)
            {
                var it = rows[idx]; var e = it.Val; int i0 = idx;
                var oe = idx < orows.Count ? orows[idx].Val : null;
                var card = Ui.Card("Block " + (idx + 1), out var c); card.Margin = new Thickness(0, 0, 0, 8);
                void Move(int d)
                {
                    var all = t2.Items; int a = all.IndexOf(it), z = all.IndexOf(rows[i0 + d]);
                    var tmp = all[a]; all[a] = all[z]; all[z] = tmp; Changed(true);
                }
                var head = Wrap();
                var icw = new StackPanel { Margin = new Thickness(0, 0, 14, 10) };
                icw.Children.Add(Ui.Label("Icon · IC"));
                icw.Children.Add(IconField(e.GetStr("IC"), "name", v => e.SetStr("IC", v), oe?.GetStr("IC")));
                head.Children.Add(icw);
                head.Children.Add(BgField("Background · BK", e.GetNum("BK"), oe?.GetNum("BK"), v => e.SetNum("BK", v), 300));
                var btns = Ui.Row(Ui.Btn("↑", () => Move(-1), true).Tip("Move up"), Ui.Btn("↓", () => Move(1), true).Tip("Move down"),
                    Ui.Btn("Remove", async () => { if (await Ui.Confirm(this, "Remove block " + (i0 + 1) + " and its text?")) { t2.Items.Remove(it); Changed(true); } }, true));
                Buttons(btns)[0].IsEnabled = i0 > 0; Buttons(btns)[1].IsEnabled = i0 < rows.Count - 1;
                btns.VerticalAlignment = VerticalAlignment.Bottom; btns.Margin = new Thickness(0, 0, 0, 10);
                head.Children.Add(btns);
                c.Children.Add(head);
                c.Children.Add(MarkupBox(() => e.GetStr("TX") ?? "", v => e.SetStr("TX", v), oe == null ? null : (oe.GetStr("TX") ?? ""), 230, "Block " + (idx + 1) + " text"));
                body.Children.Add(card);
            }
            var add = Ui.Btn("+ Add block", () =>
            {
                if (t2 == null) { t2 = LNode.Table(); n.Set("T2", t2); }
                t2.Items.Add(new LItem { Val = LNode.Make("TX", "", "IC", "inv_misc_questionmark", "BK", 1) });
                Changed(true);
            });
            add.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(add);
        }

        /// <summary>Template 3: appearance (PH), personality (PS) and history (HI), each with text, icon and background.</summary>
        void AboutSections(StackPanel body, LNode n, LNode o)
        {
            var ot3 = o.Get("T3");
            foreach (var s in Trp.T3Sections)
            {
                var key = s[0];
                LNode Get() { return n.Get("T3")?.Get(key); }
                LNode Ensure()
                {
                    var t3 = n.Get("T3"); if (t3 == null) { t3 = LNode.Table(); n.Set("T3", t3); }
                    var sec = t3.Get(key); if (sec == null || !sec.IsTable) { sec = LNode.Table(); t3.Set(key, sec); }
                    return sec;
                }
                var e = Get();
                var oe = ot3?.Get(key);
                var card = Ui.Card(s[1] + " · " + key, out var c); card.Margin = new Thickness(0, 0, 0, 8);
                var head = Wrap();
                var icw = new StackPanel { Margin = new Thickness(0, 0, 14, 10) };
                icw.Children.Add(Ui.Label("Icon · IC"));
                icw.Children.Add(IconField(e?.GetStr("IC") ?? "", "name", v => Ensure().SetStr("IC", v), oe == null ? null : (oe.GetStr("IC") ?? "")));
                head.Children.Add(icw);
                head.Children.Add(BgField("Background · BK", e?.GetNum("BK"), oe?.GetNum("BK"), v => Ensure().SetNum("BK", v), 300));
                c.Children.Add(head);
                c.Children.Add(MarkupBox(() => Get()?.GetStr("TX") ?? "", v => Ensure().SetStr("TX", v),
                    oe == null ? "" : (oe.GetStr("TX") ?? ""), 230, s[1] + " text"));
                body.Children.Add(card);
            }
        }

        /// <summary>A background picker. TRP3 uses background 1 when none is set.</summary>
        Control BgField(string label, double? val, double? orig, Action<int> set, double width)
        {
            var sp = new StackPanel { Width = width, Margin = new Thickness(0, 0, 14, 10), HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(Ui.Label(label));
            var cb = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }.Tip("Background texture from Total RP 3's list").Name(label);
            var list = backgrounds ?? Enumerable.Range(1, 60).Select(i => new KeyValuePair<int, string>(i, null)).ToList();
            int curV = (int)(val ?? 1);
            var entries = list.ToList();
            if (!entries.Any(x => x.Key == curV)) entries.Insert(0, new KeyValuePair<int, string>(curV, "(not in this version's list)"));
            foreach (var kv in entries)
            {
                var it = new ComboBoxItem { Content = Trp.BackgroundName(kv.Key, kv.Value) + (val == null && kv.Key == 1 ? "  — default" : ""), Tag = kv.Key };
                if (kv.Value != null) it.Tip(kv.Value);
                cb.Items.Add(it);
                if (kv.Key == curV) cb.SelectedItem = it;
            }
            void MarkIt() { Mark(cb, cb.SelectedItem is ComboBoxItem it && (int)it.Tag != (int)(orig ?? 1)); }
            MarkIt();
            cb.SelectionChanged += (s, e) =>
            {
                if (!(cb.SelectedItem is ComboBoxItem it)) return;
                set((int)it.Tag); MarkIt(); Changed(false);
            };
            sp.Children.Add(cb);
            return sp;
        }

        /// <summary>Text box with TRP3 markup and a live preview next to it. height NaN = fill the space.</summary>
        Control MarkupBox(Func<string> get, Action<string> set, string orig, double height, string name)
        {
            var g = new Grid();
            if (!double.IsNaN(height)) g.Height = height;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ta = new TextBox
            {
                Text = get(), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top,
                FontFamily = Trp3Editor.Theme.Mono, FontSize = 13, Padding = new Thickness(5),
            }.Name(name);
            ScrollViewer.SetVerticalScrollBarVisibility(ta, ScrollBarVisibility.Auto);
            var viewer = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var frame = new Border { BorderBrush = Ui.CardLine, BorderThickness = new Thickness(1), Child = viewer, Background = new SolidColorBrush(Color.FromRgb(42, 41, 39)) };
            var deb = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            void Upd() { viewer.Content = Preview.Render(ta.Text, x => icons == null || icons.Exists(x)); }
            deb.Tick += (s, e) => { deb.Stop(); Upd(); };
            void MarkIt() { Mark(ta, orig == null ? (ta.Text ?? "") != "" : Norm(ta.Text) != orig); }
            MarkIt();
            ta.TextChanged += (s, e) => { set(Norm(ta.Text)); MarkIt(); deb.Stop(); deb.Start(); Changed(false); };
            ta.GotFocus += (s, e) => { aboutFocus = ta; };
            if (aboutFocus == null) aboutFocus = ta;
            g.Children.Add(ta);
            Grid.SetColumn(frame, 2); g.Children.Add(frame);
            g.Margin = new Thickness(0, 0, 0, 4);
            Upd();
            return g;
        }

        /// <summary>Puts a and z around the selection of a text box, and keeps the selection.</summary>
        static void WrapSelection(TextBox ta, string a, string z)
        {
            var text = ta.Text ?? "";
            int s = Math.Clamp(Math.Min(ta.SelectionStart, ta.SelectionEnd), 0, text.Length);
            int e = Math.Clamp(Math.Max(ta.SelectionStart, ta.SelectionEnd), 0, text.Length);
            var sel = text.Substring(s, e - s);
            ta.Text = text.Substring(0, s) + a + sel + z + text.Substring(e);
            ta.Focus();
            ta.SelectionStart = s + a.Length;
            ta.SelectionEnd = s + a.Length + sel.Length;
        }

        /// <summary>Formatting toolbar: it acts on the last About text box that had the focus.</summary>
        Control AboutToolbar(Profile p)
        {
            async void WrapSel(string a, string z)
            {
                if (aboutFocus == null) { await Ui.Alert(this, "Click in a text box first."); return; }
                WrapSelection(aboutFocus, a, z);
            }
            var colors = new List<KeyValuePair<string, string>> {
                new KeyValuePair<string, string>("9d9d9d", "Poor (grey)"), new KeyValuePair<string, string>("ffffff", "Common (white)"),
                new KeyValuePair<string, string>("1eff00", "Uncommon (green)"), new KeyValuePair<string, string>("0070dd", "Rare (blue)"),
                new KeyValuePair<string, string>("a335ee", "Epic (purple)"), new KeyValuePair<string, string>("ff8000", "Legendary (orange)"),
            };
            var nameCol = p.CharStr("CH");
            if (!string.IsNullOrEmpty(nameCol)) colors.Insert(0, new KeyValuePair<string, string>(nameCol, "Name color"));
            var swatch = new Border { Width = 18, Height = 18, Margin = new Thickness(0, 0, 4, 0), BorderBrush = Trp3Editor.Theme.Line, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
            var hexBox = new TextBox { Width = 80, Text = colors[0].Key, VerticalAlignment = VerticalAlignment.Center }.Tip("Hex color, e.g. ff8000").Name("Text color");
            var colBox = new ComboBox { Width = 190, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }.Tip("Preset colors").Name("Preset colors");
            foreach (var kv in colors) colBox.Items.Add(new ComboBoxItem { Content = kv.Value, Tag = kv.Key });
            colBox.SelectedIndex = 0;
            colBox.SelectionChanged += (s, e) => { if (colBox.SelectedItem is ComboBoxItem it) hexBox.Text = (string)it.Tag; };
            void UpdSwatch() { var v = (hexBox.Text ?? "").Trim().TrimStart('#'); swatch.Background = Regex.IsMatch(v, "^[0-9a-fA-F]{6}$") ? SafeBrush(v) : Brushes.Transparent; }
            hexBox.TextChanged += (s, e) => UpdSwatch();
            UpdSwatch();
            var sizeBox = new ComboBox { Width = 70, VerticalAlignment = VerticalAlignment.Center }.Tip("Icon size").Name("Icon size");
            foreach (var z in new[] { 18, 24, 32 }) sizeBox.Items.Add(new ComboBoxItem { Content = z.ToString(), Tag = z });
            sizeBox.SelectedIndex = 1;
            var tb = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            tb.Children.Add(swatch);
            tb.Children.Add(hexBox);
            tb.Children.Add(colBox);
            var colorize = Ui.Btn("Color selection", async () =>
            {
                var c = (hexBox.Text ?? "").Trim().TrimStart('#');
                if (!Regex.IsMatch(c, "^[0-9a-fA-F]{6}$")) { await Ui.Alert(this, "Type a 6-digit hex color, e.g. ff8000."); return; }
                WrapSel("{col:" + c.ToLowerInvariant() + "}", "{/col}");
            }, true);
            colorize.Margin = new Thickness(6, 0, 14, 0);
            tb.Children.Add(colorize);
            tb.Children.Add(sizeBox);
            var iconBtn = Ui.Btn("Icon…", async () =>
            {
                var target = aboutFocus;
                var v = await IconPicker("name", "");
                if (v != null) { aboutFocus = target; WrapSel("{icon:" + v + ":" + ((ComboBoxItem)sizeBox.SelectedItem).Tag + "}", ""); }
            }, true);
            iconBtn.Margin = new Thickness(6, 0, 6, 0);
            tb.Children.Add(iconBtn);
            tb.Children.Add(Ui.Btn("Separator", () => WrapSel("\n" + Trp.Break + "\n", ""), true));
            foreach (var tag in new[] { "h1:c", "h2:c", "h3", "h3:c", "p", "p:c" })
            {
                var t0 = tag; var close = tag.Split(':')[0];
                tb.Children.Add(Ui.Btn("{" + tag + "}", () => WrapSel("{" + t0 + "}", "{/" + close + "}"), true)
                    .Tip((close == "p" ? "Paragraph" : "Heading " + close.Substring(1)) + (tag.EndsWith(":c") ? ", centered" : "")));
            }
            tb.Children.Add(Ui.Btn("Link…", async () =>
            {
                var ta = aboutFocus;
                if (ta == null) { await Ui.Alert(this, "Click in a text box first."); return; }
                var text = ta.Text ?? "";
                int s = Math.Clamp(Math.Min(ta.SelectionStart, ta.SelectionEnd), 0, text.Length), e = Math.Clamp(Math.Max(ta.SelectionStart, ta.SelectionEnd), 0, text.Length);
                var u = await Ui.Prompt(this, "Link", "Address (https://…)", "https://");
                if (string.IsNullOrEmpty(u)) return;
                var t = await Ui.Prompt(this, "Link", "Link text", text.Substring(s, e - s));
                if (t == null) return;
                ta.Text = text.Substring(0, s) + "{link*" + u + "*" + t + "}" + text.Substring(e);
                ta.Focus();
            }, true));
            foreach (var bt in tb.Children.OfType<Button>()) bt.Focusable = false;
            foreach (var bt in tb.Children.OfType<Control>()) bt.Margin = new Thickness(bt.Margin.Left, 2, bt.Margin.Right, 2);
            return tb;
        }

        static IBrush SafeBrush(string hex)
        {
            try { return new SolidColorBrush(Color.Parse("#" + hex)); } catch { return Brushes.Transparent; }
        }

        // ================================================================== tab: checks
        void TabChecks(StackPanel body)
        {
            var p = cur;
            var cs = Checker.Run(p, icons);
            body.Children.Add(Ui.Card("Checks: " + p.Label, out var c));
            var legend = Ui.Rich(12.5); legend.Margin = new Thickness(0, 0, 0, 8); legend.Foreground = Ui.Muted;
            Ui.Add(legend, "Error", Ui.Err, true);
            Ui.Add(legend, ": something that will not work in game, such as an icon that does not exist.   ");
            Ui.Add(legend, "Check", Ui.Warn, true);
            Ui.Add(legend, ": probably a mistake, such as a tag that is never closed. Neither one prevents saving.");
            c.Children.Add(legend);
            if (icons == null) c.Children.Add(Ui.T("The icon list is not available: icons are not checked.", 12.5, false, Ui.Muted));
            if (!cs.Any(x => x.Level != "info")) c.Children.Add(Ui.T("✓ No problems found.", 0, true, Ui.Ok));
            foreach (var x in cs)
            {
                var t = Ui.Rich(); t.Margin = new Thickness(0, 2, 0, 2);
                Ui.Add(t, Ui.LevelName(x.Level) + ": ", Ui.LevelBrush(x.Level), true);
                Ui.Add(t, x.Msg);
                c.Children.Add(t);
            }

            body.Children.Add(Ui.Card("All " + inst.FlavorName + " profiles", out var c2));
            var g = new Grid();
            foreach (var wd in new[] { 0.0, 80, 80 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = wd == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(wd) });
            int r = 0;
            void Put(Control el, int col) { Grid.SetRow(el, r); Grid.SetColumn(el, col); g.Children.Add(el); }
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Put(Ui.T("Profile", 0, true), 0); Put(Ui.T("Errors", 0, true), 1); Put(Ui.T("Checks", 0, true), 2);
            foreach (var q in Sorted())
            {
                r++; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cq = Checker.Run(q, icons);
                int ne = cq.Count(x => x.Level == "err"), nw = cq.Count(x => x.Level == "warn");
                var q0 = q;
                var link = Ui.Link((q.Dirty ? "● " : "") + q.Label, () => SelectProfile(q0));
                link.Margin = new Thickness(0, 3, 0, 3);
                Put(link, 0);
                Put(Ui.T(ne.ToString(), 0, false, ne > 0 ? Ui.Err : null), 1);
                Put(Ui.T(nw.ToString(), 0, false, nw > 0 ? Ui.Warn : null), 2);
            }
            c2.Children.Add(g);
        }

        // ================================================================== icon picker
        async Task<string> IconPicker(string mode, string initial)
        {
            if (icons == null) { await Ui.Alert(this, "Total RP 3's icon list is not available for this game."); return null; }
            var w = Ui.Dialog("Choose an icon" + (mode == "id" ? " (its file ID will be saved)" : ""), 900, 640);
            var dp = new DockPanel { Margin = new Thickness(12) };
            var q = new TextBox { Text = initial != null && !Regex.IsMatch(initial, "^\\d+$") ? initial : "" }.Name("Search icons");
            var info = Ui.T("", 12.5, false, Ui.Muted); info.Margin = new Thickness(0, 4, 0, 6);
            var top = new StackPanel();
            top.Children.Add(Ui.Label("Search by name (e.g. sword, holy renew) or by file ID"));
            top.Children.Add(q); top.Children.Add(info);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            string result = null;
            var cancel = Ui.Btn("Close", () => w.Close()); cancel.IsCancel = true; cancel.HorizontalAlignment = HorizontalAlignment.Right; cancel.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(cancel, Dock.Bottom); dp.Children.Add(cancel);
            var panel = new WrapPanel();
            dp.Children.Add(Scroll(panel));
            var deb = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            void Run()
            {
                panel.Children.Clear();
                var s = (q.Text ?? "").Trim().ToLowerInvariant();
                var res = new List<int>();
                if (Regex.IsMatch(s, "^\\d+$") && long.TryParse(s, out var idq)) { int i = Array.IndexOf(icons.Ids, idq); if (i >= 0) res.Add(i); }
                var words = s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0)
                    for (int i = 0; i < icons.Names.Length && res.Count < 300; i++)
                    {
                        var nm = icons.Names[i].ToLowerInvariant();
                        if (words.All(x => nm.Contains(x)) && !res.Contains(i)) res.Add(i);
                    }
                info.Text = words.Length == 0 ? "Type to search the " + icons.Names.Length + " " + inst.FlavorName + " icons." : (res.Count >= 300 ? "First 300" : res.Count.ToString()) + " results out of " + icons.Names.Length + " " + inst.FlavorName + " icons.";
                foreach (var i in res)
                {
                    var nm = icons.Names[i]; var id = icons.Ids[i];
                    var iv = new IconView(32) { Margin = new Thickness(0, 0, 6, 0) };
                    iv.Set(nm, true);
                    var bt = new Button { Width = 200, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(4), HorizontalContentAlignment = HorizontalAlignment.Left }.Tip(nm + " · " + id);
                    bt.Content = Ui.Row(iv, new TextBlock { Text = nm, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Width = 150, FontSize = 12.5 });
                    bt.Click += (s2, e2) => { result = mode == "id" ? id.ToString() : nm; w.Close(); };
                    panel.Children.Add(bt);
                }
            }
            deb.Tick += (s, e) => { deb.Stop(); Run(); };
            q.TextChanged += (s, e) => { deb.Stop(); deb.Start(); };
            w.Content = dp;
            w.Opened += (s, e) => { q.Focus(); Run(); };
            await Ui.Show(w, this);
            return result;
        }

        // ================================================================== summary & save
        static void Flatten(LNode node, string prefix, Dictionary<string, string> o)
        {
            if (node == null) return;
            if (!node.IsTable) { o[prefix] = node.Kind == LKind.Str ? node.S : node.Raw; return; }
            int ai = 0;
            foreach (var it in node.Items)
            {
                if (it.KeyRaw != null && prefix == "" && Lua.KeyEquals(it.Key, "v")) continue;
                var p = it.KeyRaw != null ? (prefix == "" ? "" : prefix + ".") + Convert.ToString(it.Key, System.Globalization.CultureInfo.InvariantCulture) : prefix + "[" + (++ai) + "]";
                Flatten(it.Val, p, o);
            }
        }

        static TextBlock Code()
        {
            var t = Ui.Rich(13); t.FontFamily = Trp3Editor.Theme.Mono; t.Background = Trp3Editor.Theme.CodeBg; t.Padding = new Thickness(6, 4); t.Margin = new Thickness(0, 2, 0, 8);
            return t;
        }

        static TextBlock DiffBlock(string a, string b)
        {
            a ??= ""; b ??= "";
            int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            int j = 0; while (j < a.Length - i && j < b.Length - i && a[a.Length - 1 - j] == b[b.Length - 1 - j]) j++;
            const int ctx = 70;
            var t = Code();
            Ui.Add(t, (i > ctx ? "…" : "") + a.Substring(Math.Max(0, i - ctx), i - Math.Max(0, i - ctx)));
            var del = a.Substring(i, a.Length - j - i); var ins = b.Substring(i, b.Length - j - i);
            if (del.Length > 0) Ui.Add(t, del, null, false, 0, Trp3Editor.Theme.DiffDel, true);
            if (ins.Length > 0) Ui.Add(t, ins, null, false, 0, Trp3Editor.Theme.DiffAdd);
            int sufEnd = Math.Min(a.Length, a.Length - j + ctx);
            Ui.Add(t, a.Substring(a.Length - j, sufEnd - (a.Length - j)) + (j > ctx ? "…" : ""));
            return t;
        }

        static readonly Dictionary<string, string> BlockLabel = new Dictionary<string, string> {
            { "characteristics", "Characteristics" }, { "character", "Character status" }, { "about", "About" }, { "misc", "Glances and roleplay style" }, { "profileName", "Profile name" },
            { "notes", "Notes" }, { "data", "Names, title and description" }, { "PE", "Glances" }, { "links", "Linked companions" } };

        static string TraitDesc(LNode chars)
        {
            var ps = chars?.Get("PS");
            if (ps == null) return "";
            return string.Join("\n", ps.ArrayItems().Where(i => i.Val.IsTable).Select((it, i) =>
            {
                var t = Trp.TraitOf(it.Val); var v = (int)(it.Val.GetNum("V2") ?? 10);
                return (i + 1) + ". " + t.Left + " " + v + " · " + (20 - v) + " " + t.Right;
            }));
        }

        static Border Section(StackPanel sec)
        {
            return new Border { BorderBrush = Ui.Accent, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 0, 0, 0), Margin = new Thickness(0, 6, 0, 10), Child = sec };
        }

        Control Summary(List<Edit> edits)
        {
            var root = new StackPanel();
            var charEdits = edits.Where(e => e.Kind == "charProfile").ToList();
            if (charEdits.Count > 0)
            {
                var sec0 = new StackPanel();
                root.Children.Add(Section(sec0));
                sec0.Children.Add(Ui.T("Characters", 16, true));
                sec0.Children.Add(Ui.T("At their next login these characters use the profile chosen here.", 12.5, false, Ui.Muted));
                string Pname(string id) { var q = id == null ? null : file.Profiles.FirstOrDefault(x => x.Id == id); return id == null ? "(none)" : q != null ? q.Label : "(missing profile " + id + ")"; }
                foreach (var e in charEdits)
                {
                    var ce = file.Characters.First(c => c.Key == e.Key);
                    sec0.Children.Add(Ui.T(CharLabel(e.Key), 0, true));
                    sec0.Children.Add(DiffBlock(Pname(ce.OrigProfileId), Pname(ce.ProfileId)));
                }
            }
            foreach (var grp in edits.Where(e => e.P != null).GroupBy(e => e.P))
            {
                var p = grp.Key;
                var sec = new StackPanel();
                var bd = Section(sec);
                var kindName = p.Comp ? "companion profile" : p.Kind == "account" ? "" : "profile";
                sec.Children.Add(Ui.T((p.Comp ? "Companion: " : "") + p.Label + (p.IsNew ? "  —  NEW " + kindName + ", from " + p.SourceName + " (ID " + p.Id + ")" : ""), 16, true));
                if (p.IsNew) sec.Children.Add(Ui.T("A complete " + kindName + " made from " + p.SourceName + " is added, with the changes made here.", 12.5, false, Ui.Muted));
                else if (p.Deleted)
                {
                    sec.Children.Add(Ui.T("DELETED: the whole " + kindName + " (ID " + p.Id + ") is removed from the file.", 13.5, true, Ui.Err));
                    if (p.Comp && LinkList(p).Count > 0) sec.Children.Add(Ui.T("Linked to " + string.Join(", ", LinkList(p).Select(l => l.Value)) + ": they will have no profile.", 12.5, false, Ui.Muted));
                    if (file.Chars.TryGetValue(p.Id, out var used) && used.Count > 0)
                        sec.Children.Add(Ui.T("Used by " + string.Join(", ", used.Select(CharLabel)) + ": at their next login they switch to the default profile.", 12.5, false, Ui.Muted));
                    root.Children.Add(bd);
                    continue;
                }
                else
                    foreach (var e in grp)
                    {
                        if (e.Kind == "profileName") { sec.Children.Add(Ui.T("Profile name", 0, true)); sec.Children.Add(DiffBlock(p.OrigName, p.Name)); continue; }
                        var b = p.B(e.Key);
                        var h = Ui.Rich(); h.Margin = new Thickness(0, 6, 0, 2);
                        Ui.Add(h, BlockLabel[e.Key], null, true);
                        if (b.Versioned) Ui.Add(h, "   (v " + Lua.FormatNum(b.OrigV) + " → " + Lua.FormatNum(b.OrigV + 1) + ")", Ui.Muted);
                        else if (e.Kind == "newBlock") Ui.Add(h, "   (new table in the profile)", Ui.Muted);
                        sec.Children.Add(h);
                        var A = new Dictionary<string, string>(); var B = new Dictionary<string, string>();
                        Flatten(b.OrigNode, "", A); Flatten(b.Node, "", B);
                        int shown = 0;
                        if (e.Key == "characteristics")
                        {
                            string da = TraitDesc(b.OrigNode), db = TraitDesc(b.Node);
                            if (da != db)
                            {
                                shown++;
                                sec.Children.Add(Ui.T("Traits (left points · right points)", 12, false, Ui.Muted));
                                var la = da.Split('\n'); var lb = db.Split('\n');
                                var t = Code();
                                for (int i = 0; i < Math.Max(la.Length, lb.Length); i++)
                                {
                                    string x = i < la.Length ? la[i] : null, y = i < lb.Length ? lb[i] : null;
                                    if (x == y) { Ui.Add(t, x + "\n"); continue; }
                                    if (!string.IsNullOrEmpty(x)) { Ui.Add(t, x, null, false, 0, Trp3Editor.Theme.DiffDel, true); Ui.Add(t, "\n"); }
                                    if (!string.IsNullOrEmpty(y)) { Ui.Add(t, y, null, false, 0, Trp3Editor.Theme.DiffAdd); Ui.Add(t, "\n"); }
                                }
                                sec.Children.Add(t);
                            }
                        }
                        foreach (var k in A.Keys.Union(B.Keys))
                        {
                            if (e.Key == "characteristics" && (k.StartsWith("PS.") || k.StartsWith("PS["))) continue;
                            A.TryGetValue(k, out var va); B.TryGetValue(k, out var vb);
                            if (va == vb) continue;
                            shown++;
                            var kl = e.Key == "notes" ? "Note about " + TargetName(k) + " (" + k + ")" : k;
                            var sf = e.Key == "misc" && k.StartsWith("ST.") ? StyleFields.FirstOrDefault(x => "ST." + x[0] == k) : null;
                            if (sf != null)
                            {
                                // roleplay style: show the words, not the numbers
                                var names = sf[0] == "6" ? GuildValues : StyleValues;
                                string Word(string x) { return x == null ? "Do not show" : int.TryParse(x, out var iv) && names.TryGetValue(iv, out var wd) ? wd : x; }
                                sec.Children.Add(Ui.T("Roleplay style · " + sf[1], 12, false, Ui.Muted));
                                sec.Children.Add(DiffBlock(Word(va) + " ", Word(vb) + " "));
                                continue;
                            }
                            sec.Children.Add(Ui.T(kl + (va == null ? " (added)" : vb == null ? " (removed)" : ""), 12, false, Ui.Muted));
                            sec.Children.Add(DiffBlock(va, vb));
                        }
                        if (shown == 0) sec.Children.Add(Ui.T("Only the order of entries changed.", 12.5, false, Ui.Muted));
                    }
                var warns = Checker.Run(p, icons).Where(c => c.Level != "info").ToList();
                if (warns.Count > 0)
                {
                    var wl = new StackPanel();
                    foreach (var c in warns) wl.Children.Add(Ui.T("• " + c.Msg, 12.5, false, Ui.LevelBrush(c.Level)));
                    var ex = new Expander
                    {
                        Header = Ui.T(warns.Count + (warns.Count == 1 ? " issue found by the checks" : " issues found by the checks") + " (they do not prevent saving)", 0, false, Ui.Warn),
                        Content = wl, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
                    };
                    sec.Children.Add(ex);
                }
                root.Children.Add(bd);
            }
            return root;
        }

        async Task<bool> ShowSummary(List<Edit> edits)
        {
            var w = Ui.Dialog("Review changes", 900, 680);
            var dp = new DockPanel { Margin = new Thickness(14) };
            var head = new StackPanel();
            head.Children.Add(Ui.T("File: " + inst.SvFile, 12.5));
            head.Children.Add(Ui.T("Before writing: a backup copy of the file, the version (v) of each changed block goes up by one, a full format check.", 12.5, false, Ui.Muted));
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            bool ok = false;
            var save = Ui.Primary(Ui.Btn("Save", () => { ok = true; w.Close(); })); save.IsDefault = true;
            var cancel = Ui.Btn("Cancel", () => w.Close()); cancel.IsCancel = true;
            var br = Ui.Row(cancel, save); br.HorizontalAlignment = HorizontalAlignment.Right; br.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(br, Dock.Bottom); dp.Children.Add(br);
            var sv = Scroll(Summary(edits)); sv.Margin = new Thickness(0, 8, 0, 0);
            dp.Children.Add(sv);
            w.Content = dp;
            await Ui.Show(w, this);
            return ok;
        }

        async void DoSave()
        {
            if (file == null || inst == null) return;
            CleanNotes();
            foreach (var lst in new[] { file.Profiles, file.Companions })
            {
                var what = lst == file.Companions ? "companion profile" : "profile";
                var unnamed = lst.FirstOrDefault(x => !x.Deleted && x.NameLine >= 0 && x.Name.Trim() == "" && (x.IsNew || x.NameDirty));
                if (unnamed != null) { await Ui.Alert(this, "A " + what + " has an empty name (ID " + unnamed.Id + "). Give it a name before saving. Nothing was written."); return; }
                var dup = lst.Where(x => !x.Deleted).GroupBy(x => x.Name).FirstOrDefault(g => g.Count() > 1);
                if (dup != null) { await Ui.Alert(this, "Two " + what + "s are named \"" + dup.Key + "\". Total RP 3 needs unique names: rename one of them before saving. Nothing was written."); return; }
            }
            var lost = file.Characters.FirstOrDefault(c => c.Dirty && c.ProfileId != null && !file.Profiles.Any(x => x.Id == c.ProfileId && !x.Deleted));
            if (lost != null) { await Ui.Alert(this, CharLabel(lost.Key) + " is set to use a profile that is being deleted. Choose another profile for this character, or keep the profile. Nothing was written."); return; }
            var edits = TrpFile.BuildEdits(file.All);
            edits.AddRange(TrpFile.CharEdits(file));   // last: the profiles they point to must exist by then
            if (edits.Count == 0) { UpdateDirty(); RenderTab(); return; }
            foreach (var e in edits)
            {
                if (e.Kind == "deleteProfile") continue;
                var v = Lua.Validate(e.Text);
                if (!v.Ok) { await Ui.Alert(this, "Format check failed for " + (e.P != null ? e.P.Label : e.Key) + " / " + (e.Key ?? e.Kind) + ":\n" + string.Join("\n", v.Messages.Take(5)), "err"); return; }
            }
            if (!await ShowSummary(edits)) return;
            await PostSave(edits, false);
        }

        /// <summary>Total RP 3 removes a note left empty: do the same before saving.</summary>
        void CleanNotes()
        {
            foreach (var p in file.All)
            {
                var b = p.B("notes");
                if (b == null || b.Node == null) continue;
                foreach (var it in b.Node.KeyedItems().Where(i => i.Val.Kind == LKind.Str && i.Val.S.Trim() == "").ToList()) b.Node.Items.Remove(it);
            }
        }

        async Task PostSave(List<Edit> edits, bool force)
        {
            var dir = inst.FlavorDir;
            var r = TrpFile.Save(inst.SvFile, file.Mtime, edits, force, () => Wow.IsRunning(dir));
            if (r.Ok)
            {
                LoadInstall(inst, true);
                await Ui.Alert(this, "Saved and checked (" + r.Validation + ").\n\nBackup copy: " + r.Backup + "\n(in the same folder as the file)", "info");
                return;
            }
            switch (r.Error)
            {
                case "wow_running":
                    wowOpen = true; UpdateDirty();
                    await Ui.Alert(this, "WoW " + inst.FlavorName + " is running: close it before saving (it would overwrite the file when it closes). Nothing was written.");
                    return;
                case "changed":
                    if (await Ui.Confirm(this, "The file was changed (for example by WoW) after you opened it.\n\nYour changes can still be written: they are applied only if the blocks you changed are still identical on disk; otherwise nothing is written.\n\nSave anyway?", "The file changed on disk"))
                        await PostSave(edits, true);
                    return;
                case "conflict":
                    await Ui.Alert(this, "Save refused, nothing was written:\n" + r.Detail + "\n\nReload the file and make your changes again.", "err");
                    return;
                case "invalid":
                    await Ui.Alert(this, "Format check failed, nothing was written:\n" + r.Detail + "\n" + string.Join("\n", r.Messages), "err");
                    return;
                default:
                    await Ui.Alert(this, "Error, nothing was written: " + r.Detail, "err");
                    return;
            }
        }

        // ================================================================== actions
        async void ResetProfile(Profile p)
        {
            if (!await Ui.Confirm(this, p.IsNew ? "Delete this unsaved new profile?" : p.Deleted ? "Keep " + p.Label + " and discard all its unsaved changes?" : "Discard all unsaved changes to " + p.Label + "?")) return;
            if (p.IsNew) { List.Remove(p); cur = Sorted().FirstOrDefault(); }
            else p.Reset();
            RenderAll();
        }

        async void UndoAll()
        {
            if (await Ui.Confirm(this, "Discard ALL unsaved changes in " + inst.FlavorName + "?")) LoadInstall(inst, true);
        }

        bool NameTaken(string name, Profile except)
        {
            return List.Any(x => x != except && !x.Deleted && x.Name == name);
        }

        void DuplicateProfile()
        {
            if (file == null || cur == null || cur.IsNew || cur.Deleted) return;
            var n = cur.Label + " (copy)";
            for (int i = 2; NameTaken(n, null); i++) n = cur.Label + " (copy " + i + ")";
            NewProfile(cur, n, "Duplicate profile");
        }

        async void DeleteProfile(Profile p)
        {
            if (p == null) return;
            if (p.IsDefault) { await Ui.Alert(this, "The default profile cannot be deleted: Total RP 3 needs it."); return; }
            if (p.IsNew) { ResetProfile(p); return; }
            var users = file.Chars.TryGetValue(p.Id, out var used) && used.Count > 0 ? used.Select(CharLabel).ToList() : new List<string>();
            var msg = "Delete the " + (p.Comp ? "companion " : "") + "profile \"" + p.Label + "\"?\n\nIt is removed from the file when you click Save (a backup copy is made first). Until then you can keep it with \"Keep this profile\"."
                + (users.Count > 0 ? "\n\nUsed by: " + string.Join(", ", users) + ".\nAt their next login these characters switch to Total RP 3's default profile; choose another profile for them with \"Characters and profiles…\" or in game." : "")
                + (p.Comp && LinkList(p).Count > 0 ? "\n\nLinked to: " + string.Join(", ", LinkList(p).Select(l => l.Value)) + ". They will have no profile." : "");
            if (!await Ui.Confirm(this, msg, "Delete profile")) return;
            p.Deleted = true;
            RenderAll();
        }

        void KeepProfile(Profile p)
        {
            p.Deleted = false;
            RenderAll();
        }

        void NewProfile() { NewProfile(comp ? null : cur, "", "New profile"); }

        async void NewProfile(Profile from, string name, string title)
        {
            if (file == null) return;
            if (comp && !file.HasCompanionList) { await Ui.Alert(this, "This file has no companion list yet: log in once with Total RP 3 in this game version, then come back."); return; }
            if (comp && title == "New profile") title = "New companion profile";
            var w = Ui.Dialog(title);
            var sp = new StackPanel { Margin = new Thickness(14), Width = 450 };
            sp.Children.Add(Ui.Label(comp ? "Start from" : "Copy from"));
            var cb = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 10) }.Name(comp ? "Start from" : "Copy from");
            if (comp) cb.Items.Add(new ComboBoxItem { Content = "(empty profile)", Tag = null });
            foreach (var p in Sorted().Where(x => !x.IsNew && !x.Deleted)) cb.Items.Add(new ComboBoxItem { Content = p.Label, Tag = p });
            foreach (var it in cb.Items.OfType<ComboBoxItem>()) if (it.Tag == from) cb.SelectedItem = it;
            if (cb.SelectedIndex < 0 && cb.Items.Count > 0) cb.SelectedIndex = 0;
            sp.Children.Add(cb);
            sp.Children.Add(Ui.Label("Name of the new profile"));
            var tb = new TextBox { Text = name ?? "" }.Name("Name of the new profile");
            sp.Children.Add(tb);
            var err = new TextBlock { Foreground = Ui.Err, FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            sp.Children.Add(err);
            sp.Children.Add(Ui.T(comp
                ? "A copy includes changes you have not saved yet, but not the links: link the new profile to a pet or mount in its Links tab or in game. It is written to the file only when you save."
                : "The new profile is a complete copy, including changes you have not saved yet, with a new ID. It is written to the file only when you save.", 12, false, Ui.Muted));
            bool ok = false;
            var bOk = Ui.Primary(Ui.Btn("Create", () =>
            {
                var nm = (tb.Text ?? "").Trim();
                if (nm == "") { err.Text = "Type a name."; return; }
                if (NameTaken(nm, null)) { err.Text = "Another profile already has this name: Total RP 3 needs unique names."; return; }
                if (cb.SelectedItem != null) { ok = true; w.Close(); }
            })); bOk.IsDefault = true;
            var bNo = Ui.Btn("Cancel", () => w.Close()); bNo.IsCancel = true;
            var r = Ui.Row(bNo, bOk); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(r);
            w.Content = sp;
            w.Opened += (s, e) => { tb.Focus(); tb.SelectAll(); };
            await Ui.Show(w, this);
            if (!ok) return;
            var src = (Profile)((ComboBoxItem)cb.SelectedItem).Tag;
            var newId = TrpFile.NewId(file.Profiles.Concat(file.Companions));
            Profile np;
            if (src == null) np = TrpFile.NewCompanion(newId, tb.Text.Trim(), icons?.IdOf("inv_box_petcarrier_01") ?? "inv_box_petcarrier_01");
            else
            {
                if (src.Blocks.Values.Any(b => b.Err != "")) { await Ui.Alert(this, "Some blocks of that profile cannot be read: choose another one."); return; }
                np = TrpFile.CloneProfile(file, src, newId, tb.Text.Trim());
            }
            List.Add(np);
            cur = np;
            RenderAll();
        }

        // ================================================================== characters → profiles
        async void ChooseCharacters(Profile focus)
        {
            if (file == null) return;
            if (file.Characters.Count == 0) { await Ui.Alert(this, "No character of " + inst.Account + " has logged in with Total RP 3 in " + inst.FlavorName + " yet: log in once with each character, then come back."); return; }
            var profs = file.Profiles.Where(x => !x.Deleted).OrderBy(x => x.IsDefault ? 0 : 1).ThenBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
            var w = Ui.Dialog("Characters and profiles", 740, 620);
            var dp = new DockPanel { Margin = new Thickness(14) };
            var top = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            top.Children.Add(Ui.T("The profile each character uses", 0, true));
            top.Children.Add(Ui.T("At its next login the character uses the profile chosen here, as if you had picked it in game. Only characters that have already logged in with Total RP 3 in " + inst.FlavorName + " (" + inst.Account + ") are listed. Nothing is written until you click Save.", 12.5, false, Ui.Muted));
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            var rows = new List<(CharEntry c, ComboBox cb)>();
            bool ok = false;
            var bOk = Ui.Primary(Ui.Btn("OK", () => { ok = true; w.Close(); })); bOk.IsDefault = true;
            var bNo = Ui.Btn("Cancel", () => w.Close()); bNo.IsCancel = true;
            var br = Ui.Row(bNo, bOk); br.HorizontalAlignment = HorizontalAlignment.Right; br.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(br, Dock.Bottom); dp.Children.Add(br);
            if (focus != null && !focus.Comp)
            {
                var hint = Ui.T("Characters using \"" + focus.Label + "\" are in bold.", 12.5, false, Ui.Muted);
                DockPanel.SetDock(hint, Dock.Bottom); dp.Children.Add(hint);
            }
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
            int r = 0;
            foreach (var c in file.Characters.OrderBy(x => RealmOf(x.Key), StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var name = new TextBlock { Text = CharLabel(c.Key), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 10, 3) };
                if (focus != null && c.ProfileId == focus.Id) name.FontWeight = FontWeight.SemiBold;
                var cb = new ComboBox { Margin = new Thickness(0, 3, 0, 3), HorizontalAlignment = HorizontalAlignment.Stretch }.Name("Profile of " + c.Key);
                foreach (var pr in profs) cb.Items.Add(new ComboBoxItem { Content = pr.Label + (pr.IsNew ? "  (new, not saved)" : ""), Tag = pr.Id });
                var curId = c.ProfileId;
                if (curId == null || !profs.Any(x => x.Id == curId))
                {
                    var gone = file.Profiles.FirstOrDefault(x => x.Id == curId);
                    cb.Items.Insert(0, new ComboBoxItem { Content = curId == null ? "(none: Total RP 3 uses the default profile)" : gone != null ? gone.Label + "  (being deleted)" : "(a profile that no longer exists: the default profile is used)", Tag = curId, Foreground = Ui.Muted });
                }
                foreach (var it in cb.Items.OfType<ComboBoxItem>()) if ((string)it.Tag == curId) cb.SelectedItem = it;
                Grid.SetRow(name, r); Grid.SetRow(cb, r); Grid.SetColumn(cb, 1);
                grid.Children.Add(name); grid.Children.Add(cb);
                rows.Add((c, cb));
                r++;
            }
            dp.Children.Add(Scroll(grid));
            w.Content = dp;
            await Ui.Show(w, this);
            if (!ok) return;
            foreach (var x in rows)
            {
                if (!(x.cb.SelectedItem is ComboBoxItem sel)) continue;
                var id = (string)sel.Tag;
                if (id != x.c.ProfileId) x.c.ProfileId = id;
            }
            RenderAll();
        }

        static string RealmOf(string key) { int i = key.LastIndexOf('-'); return i > 0 ? key.Substring(i + 1) : ""; }

        // ================================================================== import / export
        AddonInfo Addon() { return inst == null ? new AddonInfo() : AddonInfo.Read(inst.FlavorDir, inst.Flavor); }

        static FilePickerFileType TextFiles = new FilePickerFileType("Text files") { Patterns = new[] { "*.txt" }, MimeTypes = new[] { "text/plain" } };

        async void ExportProfiles(List<Profile> ps, string title, string fileName)
        {
            if (file == null) return;
            ps = ps.Where(x => !x.Deleted).ToList();
            var bad = ps.Where(x => x.Blocks.Values.Any(b => b.Err != "")).ToList();
            ps = ps.Except(bad).ToList();
            if (ps.Count == 0) { await Ui.Alert(this, bad.Count > 0 ? "This profile cannot be read completely, so it cannot be exported." : "There is no profile to export."); return; }
            string text;
            try { text = Exchange.Export(ps, Addon(), DateTime.Now); }
            catch (Exception x) { await Ui.Alert(this, "The export failed: " + x.Message, "err"); return; }
            int chars = ps.Count(x => !x.Comp), comps = ps.Count(x => x.Comp);

            var w = Ui.Dialog(title, 800, 600);
            var dp = new DockPanel { Margin = new Thickness(14) };
            var top = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            top.Children.Add(Ui.T((chars > 0 ? chars + " character profile" + (chars == 1 ? "" : "s") : "") + (chars > 0 && comps > 0 ? " and " : "") + (comps > 0 ? comps + " companion profile" + (comps == 1 ? "" : "s") : "") + ".", 0, true));
            string how;
            if (ps.Count == 1 && chars == 1)
                how = "To use it in game: Total RP 3 → Character profiles → Create profile → Import profile, then paste this text. It also works with the Import button of this editor, on another computer or another game version.";
            else if (ps.Count == 1)
                how = "Total RP 3 cannot import companion profiles in game: import this text with this editor (Import… button), on another computer or another game version.";
            else
                how = "Import this text with this editor (Import… button), on another computer or another game version. In game, Total RP 3 imports one character profile at a time: export that profile alone to paste it in game.";
            top.Children.Add(Ui.T(how, 12.5, false, Ui.Muted));
            top.Children.Add(Ui.T("Changes you have not saved are included. Private notes" + (comps > 0 ? " and companion links" : "") + " are not exported." + (bad.Count > 0 ? " Not exported, because they cannot be read completely: " + string.Join(", ", bad.Select(x => x.Label)) + "." : ""), 12.5, false, Ui.Muted));
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            var status = Ui.T("", 12.5, false, Ui.Ok);
            var copy = Ui.Primary(Ui.Btn("Copy to clipboard", async () =>
            {
                try { await TopLevel.GetTopLevel(w).Clipboard.SetTextAsync(text); status.Text = "Copied."; }
                catch (Exception x) { status.Text = "Cannot copy: " + x.Message; }
            }));
            var save = Ui.Btn("Save as file…", async () =>
            {
                try
                {
                    var f = await TopLevel.GetTopLevel(w).StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = "Save the export", SuggestedFileName = SafeFileName(fileName) + ".txt", DefaultExtension = "txt", FileTypeChoices = new[] { TextFiles },
                    });
                    if (f == null) return;
                    await using (var s = await f.OpenWriteAsync())
                    {
                        var bytes = new System.Text.UTF8Encoding(false).GetBytes(text);
                        await s.WriteAsync(bytes, 0, bytes.Length);
                    }
                    status.Text = "Saved: " + (f.TryGetLocalPath() ?? f.Name);
                }
                catch (Exception x) { status.Text = "Cannot save: " + x.Message; }
            });
            var close = Ui.Btn("Close", () => w.Close()); close.IsCancel = true;
            var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var right = Ui.Row(save, copy, close); DockPanel.SetDock(right, Dock.Right); bar.Children.Add(right);
            status.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(status);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            var tb = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = Trp3Editor.Theme.Mono, FontSize = 12.5, VerticalContentAlignment = VerticalAlignment.Top }.Name("Export text");
            ScrollViewer.SetVerticalScrollBarVisibility(tb, ScrollBarVisibility.Auto);
            dp.Children.Add(tb);
            w.Content = dp;
            await Ui.Show(w, this);
        }

        static string SafeFileName(string s)
        {
            foreach (var ch in Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' })) s = s.Replace(ch, '_');
            s = s.Trim().TrimEnd('.');
            return s == "" ? "TRP3 profile" : (s.Length > 80 ? s.Substring(0, 80) : s);
        }

        async void ImportProfiles()
        {
            if (file == null) return;
            if (!string.IsNullOrEmpty(file.ReadOnly)) { await Ui.Alert(this, "This file cannot be changed: " + file.ReadOnly + "."); return; }
            var addon = Addon();
            var w = Ui.Dialog("Import profiles", 800, 660);
            var dp = new DockPanel { Margin = new Thickness(14) };
            var top = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            top.Children.Add(Ui.T("Paste one or more exported profiles, or open a file.", 0, true));
            top.Children.Add(Ui.T("Exports from Total RP 3 in game (Character profiles → a profile's menu → Export profile) and from this editor both work. Every profile is added as a new profile of " + inst.FlavorName + " · " + inst.Account + "; your existing profiles are not changed. Nothing is written until you click Save.", 12.5, false, Ui.Muted));
            var tb = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = Trp3Editor.Theme.Mono, FontSize = 12.5, Height = 170, Margin = new Thickness(0, 6, 0, 0), VerticalContentAlignment = VerticalAlignment.Top }.Name("Import text");
            ScrollViewer.SetVerticalScrollBarVisibility(tb, ScrollBarVisibility.Auto);
            var open = Ui.Btn("Open file…", async () =>
            {
                try
                {
                    var files = await TopLevel.GetTopLevel(w).StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = "Open an export", AllowMultiple = false, FileTypeFilter = new[] { TextFiles, FilePickerFileTypes.All },
                    });
                    if (files == null || files.Count == 0) return;
                    var props = await files[0].GetBasicPropertiesAsync();
                    if (props.Size > 20UL * 1024 * 1024) { await Ui.Alert(w, "This file is too large to be a profile export."); return; }
                    await using (var s = await files[0].OpenReadAsync())
                    using (var rd = new StreamReader(s)) tb.Text = await rd.ReadToEndAsync();
                }
                catch (Exception x) { await Ui.Alert(w, "Cannot read the file: " + x.Message, "err"); }
            });
            var paste = Ui.Btn("Paste from clipboard", async () =>
            {
                try { var t = await TopLevel.GetTopLevel(w).Clipboard.TryGetTextAsync(); if (!string.IsNullOrEmpty(t)) tb.Text = t; } catch { }
            });
            var r0 = Ui.Row(open, paste); r0.Margin = new Thickness(0, 6, 0, 0);
            top.Children.Add(r0);
            top.Children.Add(tb);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);

            var found = new StackPanel();
            var info = Ui.T("", 12.5, false, Ui.Muted);
            var boxes = new List<(CheckBox cb, ImportItem it)>();
            var go = Ui.Primary(Ui.Btn("Import", null));
            var cancel = Ui.Btn("Cancel", () => w.Close()); cancel.IsCancel = true;
            var bar = Ui.Row(cancel, go); bar.HorizontalAlignment = HorizontalAlignment.Right; bar.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            DockPanel.SetDock(info, Dock.Bottom); dp.Children.Add(info);
            var foundBox = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var fl = Ui.Label("Profiles found"); DockPanel.SetDock(fl, Dock.Top); foundBox.Children.Add(fl);
            foundBox.Children.Add(Scroll(found));
            dp.Children.Add(foundBox);

            void Update()
            {
                int n = boxes.Count(x => x.cb.IsChecked == true);
                go.Content = n == 0 ? "Import" : "Import " + n + " profile" + (n == 1 ? "" : "s");
                go.IsEnabled = n > 0;
            }
            void Reread()
            {
                found.Children.Clear(); boxes.Clear();
                var items = Exchange.Read(tb.Text ?? "");
                if (items.Count == 0) found.Children.Add(Ui.T((tb.Text ?? "").Trim() == "" ? "Nothing yet." : "No exported profile found in this text: it must contain a \"-----BEGIN TRP3 PROFILE-----\" block.", 12.5, false, Ui.Muted));
                foreach (var it in items)
                {
                    var problem = it.Problem;
                    if (problem == null && it.Kind == "comp" && !file.HasCompanionList) problem = "This file has no companion list yet: log in once with Total RP 3 in this game version first.";
                    var cbx = new CheckBox { IsChecked = problem == null, IsEnabled = problem == null, Margin = new Thickness(0, 4, 0, 0) }.Name((it.Kind == "comp" ? "Companion: " : "Character: ") + it.Name);
                    var tx = Ui.Rich();
                    Ui.Add(tx, (it.Kind == "comp" ? "Companion: " : "Character: ") + it.Name, null, true);
                    var det = new List<string>();
                    if (it.Flavor != "") det.Add(it.Flavor);
                    if (it.AddonVersion != "") det.Add("Total RP 3 " + it.AddonVersion);
                    if (it.Exported != "") det.Add("exported " + it.Exported);
                    if (det.Count > 0) Ui.Add(tx, "   " + string.Join(" · ", det), Ui.Muted);
                    if (problem != null) Ui.Add(tx, "\n" + problem, Ui.Err);
                    else if (addon.Flavor != null && it.Flavor != addon.Flavor) Ui.Add(tx, "\nMade in " + it.Flavor + ": some icons, backgrounds or music may not exist in " + inst.FlavorName + " (the Checks tab lists them).", Ui.Warn);
                    cbx.Content = tx;
                    cbx.IsCheckedChanged += (s, e) => Update();
                    found.Children.Add(cbx);
                    if (problem == null) boxes.Add((cbx, it));
                }
                info.Text = boxes.Count > 0 ? "Profiles whose name is already used get a number after the name." : "";
                Update();
            }
            tb.TextChanged += (s, e) => Reread();
            List<Profile> added = null;
            go.Click += (s, e) =>
            {
                added = new List<Profile>();
                foreach (var x in boxes.Where(x => x.cb.IsChecked == true))
                {
                    var list = x.it.Kind == "comp" ? file.Companions : file.Profiles;
                    var nm = x.it.Name.Trim();
                    if (nm == "") nm = "Imported profile";
                    var baseName = nm;
                    for (int i = 2; list.Any(q => !q.Deleted && q.Name == nm); i++) nm = baseName + " (" + i + ")";
                    var id = TrpFile.NewId(file.Profiles.Concat(file.Companions));
                    var np = Exchange.MakeProfile(x.it, id, nm);
                    list.Add(np); added.Add(np);
                }
                w.Close();
            };
            Reread();
            w.Content = dp;
            w.Opened += (s, e) => tb.Focus();
            await Ui.Show(w, this);
            if (added == null || added.Count == 0) return;
            var first = added[0];
            if (first.Comp != comp) SetProfileMode(first.Comp);
            cur = first;
            RenderAll();
            await Ui.Alert(this, added.Count + " profile" + (added.Count == 1 ? " was" : "s were") + " added as new: " + string.Join(", ", added.Select(x => x.Label)) + ".\n\nThey are written to the file when you click Save.", "info");
        }

        async void OpenSettings()
        {
            var w = Ui.Dialog("Settings", 740);
            var sp = new StackPanel { Margin = new Thickness(16) };
            sp.Children.Add(Ui.T("World of Warcraft folder", 0, true));
            sp.Children.Add(Ui.T("The folder that contains _retail_, _classic_ and the other game versions. Total RP 3 profiles are found automatically for every version and account.", 12.5, false, Ui.Muted));
            var root = new TextBox { Text = S.WowRoot, Width = 560, Margin = new Thickness(0, 6, 6, 0) }.Name("World of Warcraft folder");
            var list = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 14), FontSize = 12.5 };
            void ShowFound()
            {
                var found = Wow.Discover(Wow.NormalizeRoot((root.Text ?? "").Trim()));
                list.Text = found.Count == 0 ? "No Total RP 3 profiles found in this folder." : "Found: " + string.Join(" · ", found.Select(x => x.ToString()));
                list.Foreground = found.Count == 0 ? Ui.Err : Ui.Ok;
            }
            root.TextChanged += (s, e) => ShowFound();
            var browse = Ui.Btn("Browse…", async () =>
            {
                var sprov = TopLevel.GetTopLevel(w).StorageProvider;
                IStorageFolder start = null;
                try { if (Directory.Exists(root.Text)) start = await sprov.TryGetFolderFromPathAsync(root.Text); } catch { }
                var dirs = await sprov.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "World of Warcraft folder", AllowMultiple = false, SuggestedStartLocation = start });
                var path = dirs != null && dirs.Count > 0 ? dirs[0].TryGetLocalPath() : null;
                if (path != null) root.Text = Wow.NormalizeRoot(path);
            });
            sp.Children.Add(Ui.Row(root, browse));
            sp.Children.Add(list);
            ShowFound();

            sp.Children.Add(Ui.T("App data (settings and icon cache): " + Settings.BaseDir, 12, false, Ui.Muted));
            var open = Ui.Btn("Open the app data folder", () => Ui.OpenFolder(w, Settings.BaseDir), true);
            open.HorizontalAlignment = HorizontalAlignment.Left; open.Margin = new Thickness(0, 4, 0, 0);
            sp.Children.Add(open);

            sp.Children.Add(new Border { Height = 14 });
            sp.Children.Add(Ui.T("Updates", 0, true));
            var auto = new CheckBox { Content = "Check for a new version at start (asks github.com, sends nothing else)", IsChecked = S.CheckUpdates, Margin = new Thickness(0, 4, 0, 0) }.Name("Check for updates at start");
            sp.Children.Add(auto);
            var answer = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var checkNow = Ui.Btn("Check now", () => CheckForUpdate(true, answer), true);
            var rel = Ui.Link("Releases page", () => Ui.OpenUrl(w, newRelease?.Url ?? Updates.ReleasesUrl));
            rel.VerticalAlignment = VerticalAlignment.Center;
            var ur = Ui.Row(new TextBlock { Text = "This is version " + Updates.CurrentText + ".", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, checkNow, rel, answer);
            ur.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(ur);

            bool ok = false;
            var bOk = Ui.Primary(Ui.Btn("OK", () => { ok = true; w.Close(); })); bOk.IsDefault = true;
            var bNo = Ui.Btn("Cancel", () => w.Close()); bNo.IsCancel = true;
            var r = Ui.Row(bNo, bOk); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 16, 0, 0);
            sp.Children.Add(r);
            w.Content = sp;
            await Ui.Show(w, this);
            if (!ok) return;
            if (S.CheckUpdates != (auto.IsChecked == true)) { S.CheckUpdates = auto.IsChecked == true; S.Save(); }
            var newRoot = Wow.NormalizeRoot((root.Text ?? "").Trim());
            if (string.Equals(newRoot, S.WowRoot, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) && inst != null) return;
            if (AnyDirty() && !await Ui.Confirm(this, "Your unsaved changes will be lost. Continue?")) return;
            S.WowRoot = newRoot; S.Save();
            HideBanner();
            RefreshInstalls();
            if (installs.Count == 0)
            {
                inst = null; file = null; cur = null;
                ShowBanner("No Total RP 3 profiles found in " + S.WowRoot + ".", true, ("Settings", OpenSettings));
                RenderAll();
            }
        }

        // ================================================================== updates
        /// <summary>Asks GitHub for the latest release. At start it is silent unless there is a newer one; from Settings it always answers.</summary>
        async void CheckForUpdate(bool manual, TextBlock answer = null)
        {
            if (answer != null) { answer.Text = "Checking…"; answer.Foreground = Ui.Muted; }
            var r = await Updates.Latest();
            if (r == null)
            {
                if (answer != null) { answer.Text = "Cannot reach GitHub. Check your connection, or look at the releases page."; answer.Foreground = Ui.Err; }
                return;
            }
            if (!r.Newer)
            {
                if (answer != null) { answer.Text = "No newer version: you have the latest (" + Updates.CurrentText + ")."; answer.Foreground = Ui.Ok; }
                return;
            }
            newRelease = r;
            var v = r.Version.ToString(3);
            btnVersion.Content = "v" + Updates.CurrentText + " → " + v;
            btnVersion.Foreground = Ui.Ok;
            btnVersion.Tip("TRP3 Editor " + v + " is available (you have " + Updates.CurrentText + "). Opens its download page.");
            if (answer != null) { answer.Text = "TRP3 Editor " + v + " is available (you have " + Updates.CurrentText + ")."; answer.Foreground = Ui.Ok; }
            if (!manual && !banner.IsVisible)
                ShowBanner("TRP3 Editor " + v + " is available (you have " + Updates.CurrentText + "). Download it, close this one and replace the file: your settings stay.", false,
                    ("Download", () => Ui.OpenUrl(this, r.Url)), ("Not now", HideBanner));
        }

        async void OnClosing(object sender, WindowClosingEventArgs e)
        {
            if (!closeOk && Program.ShotFile == null && AnyDirty())
            {
                e.Cancel = true;
                if (await Ui.Confirm(this, "You have unsaved changes. Close anyway?")) { closeOk = true; Close(); }
                return;
            }
            if (WindowState == WindowState.Normal) { S.Width = ClientSize.Width; S.Height = ClientSize.Height; }
            S.Save();
        }

        // ================================================================== test screenshots (--shot file.png)
        void TakeShot()
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                var el = rootPanel;
                var scale = RenderScaling;
                var size = new PixelSize((int)Math.Ceiling(el.Bounds.Width * scale), (int)Math.Ceiling(el.Bounds.Height * scale));
                using (var bmp = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale)))
                {
                    bmp.Render(el);
#pragma warning disable CS0618
                    using (var fs = File.Create(Program.ShotFile)) bmp.Save(fs);
#pragma warning restore CS0618
                }
                Close();
            };
            t.Start();
        }
    }
}

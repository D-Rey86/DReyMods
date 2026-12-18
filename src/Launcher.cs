using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static System.Windows.FontWeights;
using static System.Windows.VerticalAlignment;


class Launcher : Window
{
    const string Lime = "#C4FC70", Ink = "#101318", White = "#F6F7F9", Gray = "#ABB5C5", Panel = "#191C22", Amber = "#FFC56A";
    static Brush ColorOf(string c) => (Brush)new BrushConverter().ConvertFromString(c);
    static Thickness Gap(double t = 0, double r = 0, double b = 0, double l = 0) => new(l, t, r, b);
    static TextBlock Text(string s, double size = 15, string color = White, bool bold = false) => new() { Text = s, FontSize = size, Foreground = ColorOf(color), FontWeight = bold ? SemiBold : Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = Center };
    internal Dictionary<string, BitmapSource> artwork = new();
    static string Fallback(string name) => int.TryParse(name.TrimEnd('t'),out int id) && id>=BuiltIns ? "logo" : name;
    Image Art(string name, double width = double.NaN, double height = double.NaN) => new() { Source = artwork.TryGetValue(name, out var local) ? local : new BitmapImage(new Uri($"pack://application:,,,/Art/{Fallback(name)}.png")), Stretch = !artwork.ContainsKey(name) && Fallback(name)=="logo" ? System.Windows.Media.Stretch.Uniform : name != "0t" && name.EndsWith("t") && artwork.ContainsKey(name) ? System.Windows.Media.Stretch.Uniform : System.Windows.Media.Stretch.UniformToFill, Width = width, Height = height };
    static StackPanel Stack(params UIElement[] items) { var p = new StackPanel(); foreach (var v in items) p.Children.Add(v); return p; }
    static WrapPanel Row(params UIElement[] items) { var p = new WrapPanel { VerticalAlignment = Center }; foreach (var v in items) p.Children.Add(v); return p; }
    static Border Box(UIElement child, string bg = Panel, double pad = 16, double radius = 12, string line = "#292E36") => new() { Child = child, Background = ColorOf(bg), Padding = new Thickness(pad), CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1), BorderBrush = ColorOf(line) };
    static Button ButtonOf(object text, Action act, bool primary = false, bool flat = false)
    {
        var b = new Button { Content = text is string t ? Text(t, 14, primary ? Ink : flat ? Gray : White, true) : text, Cursor = System.Windows.Input.Cursors.Hand, Margin = Gap(3, 9, 3), Padding = flat ? new Thickness(2) : new Thickness(17, 11, 17, 11), Background = ColorOf(flat ? "Transparent" : primary ? Lime : "#252A33"), BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Left };
        var frame = new FrameworkElementFactory(typeof(Border)); frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        frame.SetValue(Border.PaddingProperty, b.Padding); frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        frame.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
        b.MouseEnter += (_, _) => b.Opacity = .78; b.MouseLeave += (_, _) => b.Opacity = 1;
        b.Click += (_, _) => { try { act(); } catch (Exception e) { Error(e.Message); } }; return b;
    }
#if TEST
    static void Error(string msg) => throw new InvalidOperationException(msg);
#else
    static void Error(string msg) => MessageBox.Show(msg, "D-Rey Mods", MessageBoxButton.OK, MessageBoxImage.Warning);
#endif
    static bool Confirm(string msg) => MessageBox.Show(msg, "D-Rey Mods", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    static Grid Columns(UIElement first, UIElement second, GridLength width)
    {
        var p = new Grid(); p.ColumnDefinitions.Add(new() { Width = width }); p.ColumnDefinitions.Add(new() { Width = width.IsStar ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
        p.Children.Add(first); Grid.SetColumn(second, 1); p.Children.Add(second); return p;
    }
    public Copy[] copies;
    List<string>[] options;
    readonly List<string> log = [];
    int selected, page;
    double libraryOffset;
    bool scanning, busy, checking, returning;
    internal Offer launcherUpdate;
    string launcherStatus = "Check for updates to look for a newer launcher.";
    string stamp = "Local catalog";
    TextBlock progress = Text("");
    CancellationTokenSource cancellation;
    string Preference(int i) => Path.Combine(Data, CacheId(i) + ".path");
    string Auto => Path.Combine(Data, "manual-checks");
    void Log(string line) { log.Insert(0, $"{DateTime.Now:HH:mm:ss}     {line}"); if (log.Count > 60) log.RemoveAt(60); }
    readonly IncludedMod included;
    readonly string bundleError;
    public Launcher(string appFolder = null)
    {
        try
        {
            included = ReadBundle(appFolder ?? AppContext.BaseDirectory);
            if (included != null) selected = included.Package.Id;
        }
        catch (Exception ex) { bundleError = "Cannot use the included ZIP. " + ex.Message; Log(bundleError); }
        try { LoadSavedFeed(); } catch(Exception e) { Log("Saved catalog unavailable. "+e.Message); }
        copies=Games.Select((_,i)=>Inspect(i,"")).ToArray();
        Title = "D-Rey Mods   •   Easy Installer"; Width = Math.Min(1350, SystemParameters.WorkArea.Width); Height = Math.Min(890, SystemParameters.WorkArea.Height); MinWidth = 920; MinHeight = 560;
        Background = ColorOf("#0E1014"); WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Loaded += async (_, _) => { await Scan(); await CheckAll(!File.Exists(Auto)); };
        Closing += (_, e) => { if (busy) { e.Cancel = true; Error("Wait for the operation to finish before closing."); } };
        Activated += async (_, _) => { if (returning && !busy) { returning = false; await Scan(); } };
        Draw();
    }
    public async Task Scan()
    {
        if (scanning || busy) return;
        scanning = true; Draw();
        try
        {
            var result = await Task.Run(() =>
            {
                var dirs = Discover(); var found = new Copy[Games.Length];
                for (int i = 0; i < Games.Length; i++)
                {
                    string saved = File.Exists(Preference(i)) ? File.ReadAllText(Preference(i)) : "";
                    bool valid = Path.IsPathFullyQualified(saved) && File.Exists(Path.Combine(saved, Games[i].Exe));
                    string root = valid ? saved : dirs[i].Count == 1 ? dirs[i][0] : "";
                    found[i] = Inspect(i, root);
                }
                return (dirs, found, art: SteamArt.Load());
            });
            artwork = result.art; options = result.dirs; copies = result.found; Log("Game scan complete");
        }
        catch (Exception e) { Error(e.Message); }
        finally { scanning = false; Draw(); }
    }
    async Task CheckAll(bool online)
    {
        if (checking || busy || scanning) return; checking = true; Draw();
        var self = online ? CheckLauncher() : Task.CompletedTask;
        if (online)
        {
            try {
                var bytes=await DownloadFeed();
                if (!scanning && !busy && MergeFeed(bytes,true))
                {
                    copies=Games.Select((_,j)=>j<copies.Length?copies[j]:Inspect(j,"")).ToArray();
                    options=null;
                    await Scan();
                    Log($"Catalog refreshed. {Games.Length} games.");
                }
            }
            catch(Exception e) { Log("Using the saved game list. "+e.Message); }
        }
        for (int i = 0; i < Games.Length; i++) { int j = i; var result = await Task.Run(() => Check(j, copies[j].Companion, online)); Log(Games[i].Name + "   •   " + result); }
        await self;
        stamp = online ? $"GitHub   •   {Live.Count(x => x)}/{Games.Length} checked   •   {DateTime.Now:HH:mm}" : "Local catalog";
        checking = false; Draw();
    }
    async Task CheckLauncher()
    {
        try
        {
            var release = await LatestLauncher();
            launcherUpdate = release != null && Rank(release.Tag)>Rank(LauncherTag) ? release : null;
            launcherStatus = launcherUpdate == null ? "Up to date" : "Update available   •   " + release.Tag;
            Log("D-Rey Mods   •   " + launcherStatus);
        }
        catch(Exception ex)
        {
            launcherUpdate = null;
            launcherStatus = "Launcher check unavailable. Try again later.";
            Log(launcherStatus + " " + ex.Message);
        }
    }
    async Task UpdateLauncher()
    {
        if (busy || checking || scanning || launcherUpdate == null) return;
        var offer = launcherUpdate;
        if (!Confirm($"Update D-Rey Mods from {LauncherTag} to {offer.Tag}?\n\n{offer.Name}   ({offer.Size/1048576.0:F1} MiB)\nGitHub • D-Rey86/DReyMods\n\nThe launcher will close and restart. Your games, settings and included mod stay in place. Changed launcher files are backed up in Data.")) return;
        busy = true; cancellation = new(); Draw();
        string stage = null;
        try
        {
            var report = new Progress<string>(s => { if (busy) progress.Text=s; });
            stage = await Task.Run(()=>PrepareLauncher(offer,report,cancellation.Token));
            cancellation.Token.ThrowIfCancellationRequested();
            progress.Text="Preparing restart…";
            await Task.Run(()=>StartHandoff(stage,offer.Tag));
            busy=false;
            Application.Current.Shutdown();
        }
        catch(Exception ex)
        {
            busy=false; Draw();
            if(stage!=null) try { Clean(stage); } catch(IOException) { }
            if(ex is OperationCanceledException && cancellation.IsCancellationRequested) Log("Launcher update cancelled.");
            else { Log(ex.Message); Error(ex.Message); }
        }
    }
    void Navigate(int n) { page = n; Draw(); }
    void Pick(int i)
    {
        string root = null;
        if (options?[i]?.Count > 0) foreach (var candidate in options[i])
            {
                var answer = MessageBox.Show("Use this copy?\n\n" + candidate + "\n\nNo continues to the next copy or Browse.", "Choose game", MessageBoxButton.YesNoCancel);
                if (answer == MessageBoxResult.Cancel) return;
                if (answer == MessageBoxResult.Yes) { root = candidate; break; }
            }
        if (root == null) { var dialog = new OpenFolderDialog { Title = "Select the folder containing " + Games[i].Exe }; if (dialog.ShowDialog() != true) return; root = dialog.FolderName; }
        Require(File.Exists(Path.Combine(root, Games[i].Exe)), "Select the folder containing " + Games[i].Exe);
        File.WriteAllText(Preference(i), root); _ = Scan();
    }
    const string Aqua = "#79E4D3";
    internal string VestVersion(Copy c)
    {
        if (c.Companion) return null;
        string tag = VestTags[c.Id];
        if (included?.Vest == true && included.Package.Id == c.Id &&
            (tag == null || Rank(included.Package.Tag) < Rank(tag))) tag = included.Package.Tag;
        return tag;
    }
    internal static bool NeedsVestUpdate(Copy c, string first) => c.Known && Rank(c.Tag) < Rank(first);
    static string Tone(Copy c) => c.Update || c.Block != "" || c.Tag == "Unknown" ? Amber : c.Known ? "#79DFB5" : Gray;
    internal Action<string> OpenLink { get; set; } = Open;
    Button FooterLink(string label, string url, string color)
    {
        var button = ButtonOf(Row(Text(label, 14, color, true), Text(" ↗", 14, color)), () => OpenLink(url), flat: true);
        button.ToolTip = url;
        button.Margin = new Thickness(0, 0, 22, 0);
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        return button;
    }
    public void Draw()
    {
        var body = new DockPanel { Background = Background };
        int n = copies.Count(c => c.Update) + (launcherUpdate == null ? 0 : 1);
        var logo = Row(Art("logo", 55, 31), Text("  D-REY ", 22, White, true), Text("MODS", 22, Lime, true)); logo.Margin = Gap(0, 40, 0, 16);
        Button Nav(string t, int j) => ButtonOf(Text(t, 15, page == j ? Lime : Gray, true), () => Navigate(j), false, true);
        var nav = Row(logo, Nav("Library    ", 0), Nav($"Updates  {n}    ", 1), Nav("Activity    ", 2), Nav("Settings", 3));
        var tools = Row(ButtonOf("Rescan", () => _ = Scan()), ButtonOf(checking ? "Checking…" : "Check for updates", () => _ = CheckAll(true)));
        var top = Box(Columns(nav, tools, new GridLength(1, GridUnitType.Star)), "#13161B", 14, 0);
        DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
        var links = Row(
            FooterLink("Report Issues", "https://tinyurl.com/D-Rey-VR-Mods-Issues", White),
            FooterLink("Support My Work", "https://ko-fi.com/drey813107", Lime),
            FooterLink("Patreon", "https://www.patreon.com/D_Rey", Lime),
            launcherUpdate == null ? (UIElement)Text("D-REY MODS    /    " + LauncherTag, 12, Gray, true)
                : ButtonOf(Text("Launcher update " + launcherUpdate.Tag + " →", 14, Lime, true), () => Navigate(1), flat:true));
        var footer = Box(Columns(progress = Text(scanning ? "Scanning game folders…" : stamp + "     •     " + copies.Count(c => c.Known) + " installed", 13, Gray), links, new GridLength(1, GridUnitType.Star)), "#13161B", 13, 0);
        DockPanel.SetDock(footer, Dock.Bottom); body.Children.Add(footer);
        var list = Stack(Text("Mod library", 23, White, true), Text(" ", 8));
        foreach (var c in copies)
        {
            var pic = Art(c.Id + "t", artwork.ContainsKey(c.Id + "t") ? 116 : 66, 66); pic.Margin = Gap(0, 14);
            var summary = Stack(Text(Games[c.Id].Name, 16, White, true), Text(" ", 5), Text("●  " + c.Status, 13, Tone(c)));
            if (VestVersion(c) is string first)
            {
                bool older = NeedsVestUpdate(c, first);
                var badge = Text(older ? "bHaptics Vest  \u00b7  Update needed" : "bHaptics Vest", 13, older ? Amber : Aqua, true);
                badge.Margin = Gap(3);
                summary.Children.Add(badge);
            }
            var entry = Columns(pic, summary, GridLength.Auto);
            ((StackPanel)entry.Children[1]).VerticalAlignment = Center;
            var tile = ButtonOf(Box(entry, selected == c.Id ? "#20291E" : Panel, 13, 12, selected == c.Id ? Lime : "#2D323B"), () => { selected = c.Id; Draw(); }, false, true);
            tile.HorizontalAlignment = HorizontalAlignment.Stretch; tile.HorizontalContentAlignment = HorizontalAlignment.Stretch; list.Children.Add(tile);
        }
        list.Margin = Gap(0, 22);
        FrameworkElement content;
        if (page == 0) {
            FrameworkElement library=list;
            if(Games.Length>BuiltIns)
            {
                var scroll=new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Max(390,Height-210) };
                scroll.ScrollChanged+=(_,e)=>{ if(e.VerticalChange!=0) libraryOffset=e.VerticalOffset; };
                scroll.ScrollToVerticalOffset(libraryOffset);
                library=scroll;
            }
            content = Columns(library, Detail(copies[selected]), new GridLength(396));
        }
        else
        {
            var col = Stack(Text(new[] { "", "Updates", "Activity", "Settings" }[page], 27, White, true), Text(" ", 12));
            if (page == 1)
            {
                var status = Stack(Text("D-Rey Mods   " + LauncherTag, 17, White, true),
                    Text(checking ? "Checking launcher…" : launcherStatus, 14, launcherUpdate==null ? Gray : Lime));
                var releaseLink = ButtonOf("Release notes ↗",()=>OpenLink(LauncherRepo + "/releases/" +
                    (launcherUpdate==null ? "latest" : "tag/" + launcherUpdate.Tag)),flat:true);
                var controls = Row(releaseLink);
                if(launcherUpdate!=null && !checking)
                    controls.Children.Add(ButtonOf("Update and restart",()=>_ = UpdateLauncher(),true));
                col.Children.Add(Box(Columns(status,controls,new GridLength(1,GridUnitType.Star))));
                col.Children.Add(Text("Mod updates",19,White,true));
                if (!copies.Any(c=>c.Update)) col.Children.Add(Text(checking ? "Checking GitHub…" : "No known mod updates. " + stamp, 16, Gray));
                foreach (var c in copies.Where(c => c.Update))
                {
                    var card = Box(Columns(Row(Art(c.Id + "t", 130, 72), Text("     " + Games[c.Id].Name + "     " + c.Tag + "   →   " + Latest[c.Id], 16, White, true)), ButtonOf("Review update", () => { selected = c.Id; Navigate(0); }, true), new GridLength(1, GridUnitType.Star))); card.Margin = Gap(0, 0, 12); col.Children.Add(card);
                }
            }
            else if (page == 2) { foreach (var l in log) col.Children.Add(Box(Text(l, 14, Gray), Panel, 12, 4)); }
            else
            {
                var auto = new CheckBox { Content = "Check GitHub for new games and updates on startup", Foreground = ColorOf(White), FontSize = 16, IsChecked = !File.Exists(Auto), Margin = Gap(18, 0, 18) };
                auto.Click += (_, _) => { try { if (auto.IsChecked == true) File.Delete(Auto); else File.WriteAllText(Auto, "1"); } catch (Exception e) { Error(e.Message); } };
                col.Children.Add(Stack(auto, Text("Metro and Planet Coaster 2 include beta releases. Other games use stable releases.", 15, Gray), Text("GitHub downloads are checked against the release SHA-256 and kept for offline maintenance.", 15, Gray), Text(" ", 16), Row(ButtonOf("Open data folder", () => Open(Data)))));
            }
            content = col;
        }
        content.Margin = new Thickness(30, 26, 30, 22);
        body.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        body.IsEnabled = !busy && !scanning;
        if (busy)
        {
            var overlay = new Grid(); overlay.Children.Add(body);
            var panel = Box(Row(progress = Text("Preparing…", 16), ButtonOf("Cancel download", () => cancellation.Cancel())), Panel, 24); panel.VerticalAlignment = Center; panel.HorizontalAlignment = HorizontalAlignment.Center; overlay.Children.Add(panel); Content = overlay;
        }
        else Content = body;
    }
    FrameworkElement Detail(Copy c)
    {
        int i = c.Id; var g = Games[i];
        var hero = new Grid { Height = 285, ClipToBounds = true };
        var photo=Art(i.ToString());
        if(i>=BuiltIns && !artwork.ContainsKey(i.ToString())) {
            photo.MaxHeight=145; photo.MaxWidth=260; photo.Opacity=.65;
            photo.HorizontalAlignment=HorizontalAlignment.Right; photo.Margin=Gap(0,30);
        }
        hero.Children.Add(photo);
        hero.Children.Add(new Border { Background = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(245, 9, 12, 17), System.Windows.Media.Color.FromArgb(20, 0, 0, 0), 0.0) });
        string title = i>=BuiltIns ? g.Name : new[] { "METRO 2033", "SUPERMARKET", "CULTIC VR", "I KNOW A GUY", "PLANET COASTER 2" }[i];
        string sub = i>=BuiltIns ? "" : new[] { "REDUX LEGACY VR", "SIMULATOR VR", "", c.Companion ? "FLATSCREEN COMPANION" : "SHADY LIFE SIMULATOR VR", "VR" }[i];
        var heading = Text(title, i>=BuiltIns ? 30 : 48, White, true); heading.FontFamily = new FontFamily("Bahnschrift");
        var labels = Stack(Text(c.Companion ? "COMPANION" : "P C   V R    M O D", 13, Lime, true), Text(" ", 8), heading, Text(sub, 29, White, true), Text(" ", 12), Text(g.Requirements, 14, White, true));
        labels.VerticalAlignment = Bottom; labels.Margin = new Thickness(30); hero.Children.Add(labels);
        var actions = Row();
        void Add(string t, Action a, bool primary = false, bool enabled = true, string hint = null)
        {
            var button = ButtonOf(t, a, primary);
            button.IsEnabled = enabled;
            if (!enabled) button.Opacity = .49;
            if (hint != null) { button.ToolTip = hint; ToolTipService.SetShowOnDisabled(button, true); }
            actions.Children.Add(button);
        }
        bool empty = c.Tag == "", clean = c.Ready, metro = i == 0;
        bool located = c.Root != "";
        bool canInstall = empty && (!located || clean);
        var packed = BundleAction(c,included?.Package);
        bool supplied = packed != null;
        bool companionBundle = supplied && included.Package.Comp;
        void StartInstall(bool companion)
        {
            if (!located) Pick(i); else _ = Change(c, "Install", companion, bundled: supplied && companionBundle == companion);
        }
        void Maintain(string action)
        {
            _ = Change(c, action, c.Companion, bundled: packed == action && (action != "Update" || Rank(included.Package.Tag) >= Rank(Latest[i])));
        }
        if (!located && options?[i]?.Count > 1) Add("Choose game copy", () => Pick(i), true);
        Add(metro ? "Play via Metro ↗" : "Play", () => Play(c), c.Playable && !empty, c.Playable,
            metro ? "Open Metro’s launcher to choose the runtime and play." : empty ? "Start the game through Steam without installing the mod." : "Start through Steam.");
        Add(packed == "Install" && !companionBundle ? (i == 3 ? "Install included VR" : "Install included mod") : i == 3 ? "Install VR" : "Install", () => StartInstall(false), canInstall && !companionBundle, canInstall, !located ? "Locate the game first." : empty ? "Install the latest release." : "Already installed. Use Reinstall to repair files.");
        if (i == 3 && empty) Add(companionBundle ? "Install included Companion" : "Install Companion", () => StartInstall(true), companionBundle, canInstall);
        if (packed == "Update" && Rank(included.Package.Tag) != Rank(Latest[i]))
            Add("Install included " + included.Package.Tag, () => _ = Change(c,"Update",c.Companion,bundled:true),true);
        Add(c.Update ? "Update to " + Latest[i] : "Update", () => Maintain("Update"), c.Update && c.Maintain, c.Maintain && c.Update, c.Update ? "Install the newer GitHub release here." : "No newer release for this copy.");
        Add("Reinstall", () => Maintain("Reinstall"), false, c.Maintain, "Verify and restore the installed release.");
        Add("Uninstall", () => Maintain("Uninstall"), false, c.Maintain, "Remove the mod and keep saves and settings.");
        if (metro && clean && !c.VerifiedMetro && c.Known && Rank(c.Tag) >= Rank(Current(0).Tag)) Add("Verify Metro launcher", () => _ = Change(c, "Verify", false), true);
        if (!empty && !c.Known && !c.VerifiedMetro) Add("Installation guide ↗", () => Open(Url(i) + "#readme"));
        var info = Stack(actions, Text(" ", 11), Text(c.Status + (c.Known ? "   •   " + c.Tag : "") + "     /     " + (Live[i] ? "GitHub" : "Saved") + "   " + Latest[i], 15, Tone(c), true), Text(" ", 14));
        if (bundleError != null) info.Children.Add(Text(bundleError,15,Amber));
        if (supplied) info.Children.Add(Text("Included ZIP   •   " + included.Package.Tag + (i==3 ? (companionBundle ? "   •   Companion" : "   •   VR") : "") + "   •   " + (packed=="Install" ? "Available offline" : packed=="Reinstall" ? "Available for repair" : "Ready to update"),15,Lime));
        if (c.Known && !c.Managed && c.Maintain) info.Children.Add(Text("Manual installation recognized. Matching mod files can be managed here.", 15, Lime));
        if (metro && c.Tag.Contains("-test.")) info.Children.Add(Text("This early test has no Metro launcher. Update to enable Play via Metro.", 15, Amber));
        if (c.Block != "") info.Children.Add(Text(c.Block, 15, Amber));
        if (!empty && !c.Known && !c.VerifiedMetro) info.Children.Add(Text("Ownership is unverified. Keep this copy intact and follow the original removal or migration guide.", 15, Amber));
        if (c.VerifiedMetro && !c.Managed && !c.ManualMetro) info.Children.Add(Text("The launcher matches a GitHub release. The mod record is local, so only launch is enabled.", 15, Lime));
        if (c.Managed && i == 0 && c.VerifiedMetro) info.Children.Add(Text("Manage this copy here. Play opens Metro’s runtime picker.", 15, Lime));
        if (c.Update && c.Maintain && i != 0 && clean) info.Children.Add(Text("Update directly from D-Rey86/" + g.Repo + " on GitHub.", 15, Lime));
        if (VestVersion(c) is string first)
        {
            bool older = NeedsVestUpdate(c, first);
            string setup = i switch
            {
                0 => "Enable bHaptics Vest in Controls.",
                2 => "Enable bHaptics TactSuit in VR Options.",
                _ => "See the mod guide for setup."
            };
            info.Children.Add(Text(" ", 8));
            info.Children.Add(Text(older ? $"Update to {first} or later for bHaptics Vest support." :
                $"bHaptics Vest ({first}+)   \u2022   Run bHaptics Player. {setup}", 14, older ? Amber : Aqua, true));
        }
        info.Children.Add(Text(" ", 10)); info.Children.Add(Text(g.Info, 15, Gray));
        var links = Row(ButtonOf("Release notes  ↗    ", () => Open(Url(i) + "/releases/tag/" + Latest[i]), false, true), ButtonOf("GitHub  ↗    ", () => Open(Url(i)), false, true));
        if (c.Root != "" && clean && empty) links.Children.Add(ButtonOf("Use local ZIP", () => _ = Change(c, "Install", false, true), false, true));
        if (i == 4 && c.Maintain && !c.Repair && clean) links.Children.Add(ButtonOf("Cheeky session", () => Play(c, true), false, true));
        links.Margin = Gap(14); info.Children.Add(links);
        info.Margin = new Thickness(26, 19, 26, 19);
        var folder = Box(Columns(Text(c.Root == "" ? "Choose the game’s local files folder" : c.Root, 13, Gray), ButtonOf("Browse", () => Pick(i), false, true), new GridLength(1, GridUnitType.Star)), "#15181D", 15, 0);
        var card = Box(Stack(hero, info, folder), Panel, 0); card.VerticalAlignment = VerticalAlignment.Top; return card;
    }
    internal Action<string> StartSteam { get; set; } = Open;
    void Play(Copy c, bool cheeky = false)
    {
        Require(c.Playable && Inspect(c.Id, c.Root) == c, "Game changed. Rescan first.");
        Idle(c.Id); var target = PlayTarget(c);
        if (c.Id == 0) { Process.Start(new ProcessStartInfo(target) { WorkingDirectory = c.Root, UseShellExecute = true }); returning = true; }
        else
        {

            if (cheeky) { Require(Hash(Child(c.Root, "launch.ps1")) == CheekyHash, "Unverified session launcher."); _ = Session(c); }
            else StartSteam(target);
        }
        Log("Launch requested   •   " + Games[c.Id].Name);
    }
    async Task Session(Copy c) { try { await Script(c.Root, "launch.ps1"); } catch (Exception e) { Error(e.Message); } }
    async Task Change(Copy c, string action, bool comp, bool local = false, bool bundled = false)
    {
        if (busy || scanning) return;
        try
        {
            int i = c.Id;
            string zip = null;
            if (local)
            {
                var pick = new OpenFileDialog { Filter = "Release ZIP|*.zip" };
                if (pick.ShowDialog() != true) return;
                zip = pick.FileName;
                if (i == 3) comp = Path.GetFileName(zip).Contains("-Companion-", StringComparison.OrdinalIgnoreCase);
            }
            if (checking && !bundled && !(i == 0 && action == "Uninstall")) { Error("Wait for the GitHub check to finish."); return; }

            string tag = action is "Reinstall" or "Uninstall" or "Verify" ? c.Tag : Latest[i];
            if (action == "Uninstall" && i == 3 && tag == "v1.0.0") tag = Current(i, comp).Tag;
            if (bundled) tag = included.Package.Tag;
            if (action == "Update") Require(Rank(tag) > Rank(c.Tag), "Rescan to check the current version.");
            if (!bundled && i == 3 && action == "Install" && File.Exists(Path.Combine(Data, i + ".json")))
                tag = Select(i, File.ReadAllText(Path.Combine(Data, i + ".json")), comp);
            Package pkg;
            if (bundled)
            {
                pkg = included.Package;
                Require(BundleAction(c,pkg)==action && pkg.Comp==comp,"This package does not match the selected copy.");
                zip = included.File;
            }
            else if (local)
            {
                var sha = Hash(zip);
                pkg = History(i, comp).FirstOrDefault(p => p.Sha == sha) ?? await Resolve(i, comp, tag);
                Require(sha == pkg.Sha && Rank(pkg.Tag) >= Rank(Current(i, comp).Tag), "Choose a complete matching player ZIP.");
            }
            else pkg = await Resolve(i, comp, tag);
            if (busy || scanning || copies[i] != c) return;
            string extra = action == "Verify" ? "\nCompare the installed launcher to the GitHub release. No game files will change." : c.ManualMetro ? "\nOnly matching mod files are changed. Keep your original pre-mod backups to restore any originals you replaced manually." : c.Known && !c.Managed ? "\nThis existing installation will be matched against its release. Shared files and unrelated changes are preserved." : i == 0 ? (action == "Install" ? "\nThe Metro installer will handle setup." : "\nCalibration is kept. Backups stay in Metro2033ReduxVR_Backups or the launcher’s Data folder.") : "";
            var source = i == 0 && action == "Uninstall" && (!c.ManualMetro || IndexedMetro(c.Tag)) ? "Offline removal using verified Metro files" : $"{pkg.Name}   ({pkg.Size / 1048576.0:F1} MiB)";
            if (i == 3 && c.Tag == "v1.0.0")
            {
                if (action == "Reinstall") extra += "\nAlso uses the matching v1.0.1 ZIP for offline dependencies. Your mod stays on v1.0.0.";
                if (action == "Uninstall") extra += "\nRemoves v1.0.0 using the v1.0.1 uninstaller.";
            }
            var origin = bundled ? "Included ZIP" : local ? "Local ZIP" : "GitHub";
            if (bundled) extra += "\nUse only bundles you trust. This ZIP can run mod installers and is checked against the included checksum.";
            if (!Confirm($"{action}   •   {Games[i].Name}\n{origin} • D-Rey86/{Games[i].Repo}   {pkg.Tag}\n\n{c.Root}\n\n{source}\n\nSettings and saves will be retained.{extra}\n\nContinue?")) return;
            cancellation = new(); busy = true; Draw();
            var report = new Progress<string>(s => { if (busy) progress.Text = s; });
            try { await Task.Run(() => Execute(c, pkg, action, zip, report, cancellation.Token)); Log($"{action} verified   •   {Games[i].Name}"); MessageBox.Show("Verified installation state for " + Games[i].Name, "D-Rey Mods"); }
            finally { busy = false; await Scan(); }
        }
        catch (Exception e) { Log(e.Message); Error(e.Message); }
    }
#if TEST
    internal void PreviewGame(int index) {selected=index; Draw();}
#else
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--verify-catalog",var file])
        {
            try { Require(File.Exists(file),"Missing catalog."); LoadFeedFile(file); }
            catch { Environment.ExitCode=3; }
            return;
        }
        if (args is ["--verify-bundle"]) { Environment.ExitCode = VerifyBundle(); return; }
        if (args is ["--verify-launcher",var tag])
        {
            try { VerifyLauncher(tag); } catch { Environment.ExitCode=3; }
            return;
        }
        if (args is ["--apply-launcher",var pid,var current,var target])
        {
            try { FinishHandoff(int.Parse(pid),current,target); }
            catch(Exception ex) { Environment.ExitCode=4; Error("Launcher update stopped. Check Data for recovery files.\n"+ex.Message); }
            return;
        }
        if (args is ["--after-update",var worker,var stage])
            try { AfterUpdate(int.Parse(worker),stage); } catch(Exception) { /* A locked staging folder can be removed later. */ }
        using var single = new Mutex(true, SingleLauncher, out bool first);
        if (!first) { Error("D-Rey Mods is already running. Close it before opening another copy."); return; }
        try { Directory.CreateDirectory(Data); new Application().Run(new Launcher()); } catch (Exception e) { Error(e.Message); }
    }
#endif
}

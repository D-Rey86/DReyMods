global using System.IO;
global using System.Diagnostics;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Security.Cryptography;
global using System.Net.Http;
global using static Core;
using Microsoft.Win32;

record Package(int Id, string Tag, bool Comp, string Name, string Sha, string Key, long Size, bool Current);
record Game(string Name, string Repo, int Steam, string Exe, string Key, string Requirements, string Info);
record Copy(int Id, string Root, string Tag, bool Companion, bool Managed, string Block, string SteamPath, bool VerifiedMetro = false, bool Repair = false, bool ManualMetro = false)
{
    public bool Known => Tag != "" && Tag != "Unknown";
    public bool Update => Known && Rank(Tag) < Rank(Latest[Id]);
    public bool Ready => Root != "" && Block == "";
    public bool Maintain => Ready && Known && (Id != 0 || Managed || ManualMetro);
    public bool Playable => Ready && !Repair && (Id != 0 || VerifiedMetro);
    public string Status => Root == "" ? "Locate game" : Block != "" ? "Needs attention" : Repair ? "Repair needed" : Tag == "Unknown" ? "Local or modified copy" : Update ? "Update Available" : Known ? (Live[Id] ? "Up to date" : "Installed") : "Not installed";
}
static partial class Core
{
    public static Game[] Games = [
    new("Metro 2033 Redux Legacy VR","Metro2033ReduxVR",286690,"metro.exe","Metro 2033 Redux VR.exe","Steam or GOG   •   Legacy 1.0.0.3   •   SteamVR / OpenXR","Use Metro’s launcher for runtime selection and calibration. Run Legacy once before the first install."),
 new("Supermarket Simulator VR","SupermarketSimulatorVR",2670630,"Supermarket Simulator.exe",@"BepInEx\plugins\SupermarketSimulatorVR\SupermarketSimulatorVR.dll","Steam   •   OpenXR / DX11","Includes the matching BepInEx loader and OpenXR bridge. Start your headset runtime first. Press both sticks for VR settings."),
 new("CULTIC VR","CulticVR",1684930,"CULTIC.exe",@"BepInEx\plugins\CulticVR.dll","Steam   •   Windows x64   •   OpenXR","Start your OpenXR runtime before playing. Chapter Two requires the DLC."),
 new("I Know a Guy VR","IKnowAGuyVR",4173620,"I Know a Guy.exe",@"BepInEx\plugins\IKnowAGuyVR.SubsystemProbe.dll","Steam   •   OpenXR / DX11","Choose VR for headset play or Companion for flatscreen multiplayer. Only one package can be active."),
 new("Planet Coaster 2 VR","PlanetCoaster2VR",2688950,"PlanetCoaster2.exe","version.dll","Steam   •   OpenXR / DX12","Connect your headset first. Standard play does not require DLSS. Cheeky is optional for supported NVIDIA systems.")];
    public const string CompanionKey = @"BepInEx\plugins\IKnowAGuyVR.Companion.dll";
    public static Package[] Catalog = JsonSerializer.Deserialize<Package[]>(typeof(Core).Assembly.GetManifestResourceStream("DReyMods.catalog.json"));
    public static string Data = Path.Combine(AppContext.BaseDirectory, "Data");
    public static Package Current(int i, bool comp = false) => Catalog.Single(p => p.Current && p.Id == i && p.Comp == comp);
    public static string[] Latest = Games.Select((g, i) => Current(i).Tag).ToArray();
    public static bool[] Live = new bool[5];
    public static string[] Steam = new string[5];
    public static string Url(int i) => "https://github.com/D-Rey86/" + Games[i].Repo;
    public static string Hash(string file) { using var f = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(f)); }
    public static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    public static Version Rank(string tag)
    {
        var m = Regex.Match(tag ?? "", @"^v(\d{1,6})\.(\d{1,6})\.(\d{1,6})(?:-(test|alpha|beta)\.(\d{1,6}))?\z");
        if (!m.Success) return new Version(0, 0);
        int N(int j) => int.Parse(m.Groups[j].Value);
        return new(N(1), N(2), N(3), m.Groups[4].Value switch { "test" => N(5), "alpha" => 1000000 + N(5), "beta" => 2000000 + N(5), _ => 3000000 });
    }
    // Only positive declarations on eligible VR releases count. Keep the earliest
    // matching tag regardless of GitHub ordering or later notes omitting the feature.
    static readonly string[] VestStart = ["v0.1.0-beta.1", null, "v1.1.0", null, null];
    internal static string[] VestTags = (string[])VestStart.Clone();
    internal static bool AnnouncesVest(string notes) => Regex.IsMatch(notes ?? "",
        @"^[ \t]*(?:[-*+] +)?(?:\*\*)?(?:(?:added|adds|introduces) +(?:optional +)?bHaptics(?: +(?:vest|TactSuit))? +support|bHaptics(?: +(?:vest|TactSuit))? *: *(?:yes|supported|enabled)|bHaptics(?: +(?:vest|TactSuit))? +support +added)(?:\*\*)?\.?[ \t]*\r?$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    public static string Select(int i, string json, bool comp = false) => Select(i, json, comp, out _);
    static string Select(int i, string json, bool comp, out string vest)
    {
        vest = i < BuiltIns ? VestStart[i] : null;
        var best = ""; using var doc = JsonDocument.Parse(json);
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var offer = Asset(i, r, comp);
            if (!comp && offer != null && (vest == null || Rank(offer.Tag) < Rank(vest)) &&
                r.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String && AnnouncesVest(body.GetString()))
                vest = offer.Tag;
            if (offer != null && Rank(offer.Tag) > Rank(best)) best = offer.Tag;
        }
        Require(best != "", "No eligible player package."); return best;
    }
    static HttpClient Client() { var c = new HttpClient { Timeout = TimeSpan.FromMinutes(12) }; c.DefaultRequestHeaders.UserAgent.ParseAdd("DReyMods/1.2.0"); return c; }
    static readonly HttpClient http = Client();
    public static async Task<string> Check(int i, bool comp, bool online)
    {
        void ReadList(string json)
        {
            var candidate = Select(i, json, comp, out var vest);
            Latest[i] = i >= BuiltIns && Rank(Current(i).Tag)>Rank(candidate) ? Current(i).Tag : candidate;
            VestTags[i] = vest;
        }
        string cache = Path.Combine(Data, CacheId(i) + ".json"), etag = cache + ".etag"; Live[i] = false;
        try
        {
            try { if (File.Exists(cache)) ReadList(File.ReadAllText(cache)); } catch { if (File.Exists(etag)) File.Delete(etag); }
            if (!online) return "Saved catalog";
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/D-Rey86/" + Games[i].Repo + "/releases?per_page=100");
            if (File.Exists(cache) && File.Exists(etag)) req.Headers.TryAddWithoutValidation("If-None-Match", File.ReadAllText(etag));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            using var resp = await http.SendAsync(req, timeout.Token);
            if ((int)resp.StatusCode != 304)
            {
                resp.EnsureSuccessStatusCode(); var json = await resp.Content.ReadAsStringAsync(); ReadList(json);
                File.WriteAllText(cache, json); File.WriteAllText(etag, resp.Headers.ETag?.ToString() ?? "");
            }
            Live[i] = true; return Latest[i];
        }
        catch (Exception e) { return "Saved catalog • " + e.Message; }
    }
    public static List<string>[] Discover(string steamRoot = null, bool gog = true)
    {
        var result = Games.Select(g => new List<string>()).ToArray();
        Array.Fill(Steam, "");
        void Add(int i, string dir, bool steam = false)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir) || !Path.IsPathFullyQualified(dir) || !File.Exists(Path.Combine(dir, Games[i].Exe))) return;
                dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
                if (!result[i].Contains(dir, StringComparer.OrdinalIgnoreCase)) result[i].Add(dir);
                if (steam) Steam[i] = dir;
            }
            catch { }
        }
        steamRoot ??= Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", "") as string ?? "";
        List<string> roots = [steamRoot];
        try { foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(steamRoot, @"steamapps\libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\"")) roots.Add(m.Groups[1].Value.Replace(@"\\", @"\")); } catch { }
        foreach (var root in roots.Distinct()) for (int i = 0; i < Games.Length; i++) try
                {
                    if (!Path.IsPathFullyQualified(root)) continue;
                    var apps = Path.Combine(root, "steamapps");
                    var name = Regex.Match(File.ReadAllText(Path.Combine(apps, $"appmanifest_{Games[i].Steam}.acf")), "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
                    if (name.Length > 0 && Path.GetFileName(name) == name && name != "..") Add(i, Path.Combine(apps, "common", name), true);
                }
                catch { }
        if (gog) foreach (var hive in new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node", @"HKEY_LOCAL_MACHINE\SOFTWARE", @"HKEY_CURRENT_USER\SOFTWARE" }) try { Add(0, Registry.GetValue(hive + @"\GOG.com\Games\1436434037", "path", "") as string); } catch { }
        return result;
    }
    public static Copy Inspect(int i, string root)
    {
        if (string.IsNullOrEmpty(root)) return new(i, "", "", false, false, "", Steam[i]);
        var g = Games[i]; string P(string f) => Path.Combine(root, f);
        bool Has(string f) => File.Exists(P(f));
        try
        {
            Require(Has(g.Exe), "Game executable missing. Browse to the game folder.");
            string gameHash = i == 0 ? Hash(P(g.Exe)) : "";
            bool good = i != 0 || gameHash is "183EF65212E351C55A2832C3F3C8B04616B153697913D33B1E27683163F14E15" or "1C67EA9FB9B13B5A17440535AC547C363EE9C9A3629BCC5870ACC3829D2B5A3F";
            string block = good ? "" : "Metro requires Legacy 1.0.0.3 on Steam or GOG.";
            bool comp = i == 3 && Has(CompanionKey);
            var key = comp ? CompanionKey : g.Key;
            string record = i switch { 0 => "Metro2033ReduxVR.install.json", 2 => "CulticVR-install.json", 3 => @".IKnowAGuyVR\" + (comp ? "Companion" : "VR") + "-state.json", _ => Receipt };
            var hash = Has(key) ? Hash(P(key)) : "";
            if (i == 0) return InspectMetro(root, gameHash, block, hash, Child(root, record));
            var pkg = History(i, comp).Where(p => p.Key == hash).OrderByDescending(p => Rank(p.Tag)).FirstOrDefault();
            string tag = pkg?.Tag ?? (Has(key) || Has(record) && i != 3 || Has(key + ".disabled") ? "Unknown" : "");
            bool owned = Has(record) && pkg != null;
            bool repair = false, previouslyRemoved = false;
            if (owned && i == 2)
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(Child(root, record)));
                owned = doc.RootElement.GetProperty("schema").GetInt32() == 1 && doc.RootElement.GetProperty("files").EnumerateArray().Count(f => f.GetProperty("relative").ToString().Replace('/', '\\').Equals(key, StringComparison.OrdinalIgnoreCase) && f.GetProperty("sha256").ToString().Equals(hash, StringComparison.OrdinalIgnoreCase)) == 1;
            }
            if (owned && i == 3)
            {
                using var state = JsonDocument.Parse(File.ReadAllText(Child(root, record)));
                var file = Child(root, @".IKnowAGuyVR\" + state.RootElement.GetProperty("Receipt").ToString());
                using var doc = JsonDocument.Parse(File.ReadAllText(file)); var r = doc.RootElement;
                previouslyRemoved = r.GetProperty("Role").ToString() == (comp ? "Companion" : "VR") && r.GetProperty("Action").ToString() == "Uninstall";
                var stated = "v" + r.GetProperty("Version").ToString(); owned = r.GetProperty("Role").ToString() == (comp ? "Companion" : "VR") && History(i, comp).Any(p => p.Tag == stated && p.Key == hash) && r.GetProperty("Action").ToString() != "Uninstall"; if (owned) tag = stated;
            }
            if (Direct(i) && Has(record))
            {
                var rec = JsonSerializer.Deserialize<Record>(File.ReadAllText(Child(root, record)));
                var recorded = History(i, false).FirstOrDefault(p => p.Tag == rec.Tag); owned = rec.Root.Equals(root, StringComparison.OrdinalIgnoreCase) && recorded != null && rec.Owned.Contains(key, StringComparer.OrdinalIgnoreCase) && (hash == "" || hash == recorded.Key); if (owned) tag = rec.Tag;
                if (owned && hash == "") { repair = true; tag = rec.Tag; }
            }
            if (i == 3 && (comp && Has(g.Key) || Has(g.Key + ".disabled") || Has(CompanionKey + ".disabled"))) { owned = false; tag = "Unknown"; }
            if (i == 4 && Has("dxgi.dll") && tag == "") block = "An existing dxgi.dll needs to be checked before installing.";
            if (i is 2 or 3 && Has(record) && pkg != null && !owned && !previouslyRemoved) block = "The installation record does not match this mod. Preserved all files.";
            if (Direct(i) && Has(Receipt) && !owned) block = "Incomplete installation. Check recovery records before making changes.";
            return new(i, root, tag, comp, owned, block, Steam[i], false, repair);
        }
        catch (Exception e) { return new(i, root, "Unknown", false, false, e.Message, Steam[i]); }
    }
}
static partial class Core { public const string CheekyHash = "4A6B6E396D84BCD4C4CE6D9657C62BF1EF1DB77629265DF2732ED6E98E648A49"; }




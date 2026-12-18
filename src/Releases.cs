using System.IO.Compression;

static partial class Core
{
    static string AssetName(int i, string t, bool comp)
    {
        var v = t[1..];
        return (i switch
        {
            0 when t == "v0.1.0-beta.1" => "Metro2033ReduxVR-Beta-2026-12-06-r2",
            0 => "Metro2033ReduxVR-" + t,
            1 => "SupermarketSimulatorVR-" + v,
            2 => "CulticVR-" + v + "-windows-x64",
            3 => "IKnowAGuyVR-" + (comp ? "Companion-" : "VR-") + v,
            4 => "PC2VR-" + t,
            >= BuiltIns => Games[i].Repo + "-" + t,
            _ => throw new InvalidDataException("Unknown game.")
        }) + ".zip";
    }

    // The release list is used for display. Always fetch a fresh, specific tag
    // before first trusting an asset outside the installed package history.
    public static Package Asset(int i, JsonElement release, bool comp)
    {
        string tag = release.GetProperty("tag_name").GetString();
        if (i >= BuiltIns && !Stable(tag)) return null;
        if (Rank(tag) <= new Version(0, 0) || release.GetProperty("draft").GetBoolean() || tag.Contains("alpha") || tag.Contains("-test.")) return null;
        if ((tag.Contains('-') || release.GetProperty("prerelease").GetBoolean()) && i != 0 && i != 4) return null;
        string name = AssetName(i, tag, comp);
        var matches = release.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("name").GetString() == name).ToArray();
        if (matches.Length != 1) return null;
        var asset = matches[0];
        long size = asset.GetProperty("size").GetInt64();
        if (size is <= 0 or >= 1073741824 || asset.GetProperty("state").ToString() != "uploaded" ||
           asset.GetProperty("browser_download_url").ToString() != $"{Url(i)}/releases/download/{tag}/{name}" ||
           !asset.TryGetProperty("digest", out var digest) || !Regex.IsMatch(digest.ToString(), @"^sha256:[a-f0-9]{64}\z")) return null;
        return new(i, tag, comp, name, digest.ToString()[7..].ToUpperInvariant(), "", size, false);
    }

    public static IEnumerable<Package> History(int id, bool comp)
    {
        foreach (var p in Catalog.Where(p => p.Id == id && p.Comp == comp)) yield return p;
        if (!Directory.Exists(Data)) yield break;
        foreach (var file in Directory.EnumerateFiles(Data, $"release-{CacheId(id)}-{comp}-*.json"))
        {
            Package p;
            try { p = JsonSerializer.Deserialize<Package>(File.ReadAllText(file)); } catch { continue; }
            if (id >= BuiltIns && p != null) {
                if (!Stable(p.Tag) || Catalog.Any(x=>x.Id==id && x.Tag==p.Tag)) continue;
                p=p with { Id=id };
            }
            if (p == null || p.Id != id || p.Comp != comp || Rank(p.Tag) <= new Version(0, 0) || p.Name != AssetName(id, p.Tag, comp)
               || !Regex.IsMatch(p.Sha ?? "", "^[A-F0-9]{64}$") || !Regex.IsMatch(p.Key ?? "", "^[A-F0-9]{64}$")
               || p.Size is <= 0 or >= 1073741824) continue;
            yield return p;
        }
    }
    static void Remember(Package p)
    {
        string dest = Path.Combine(Data, $"release-{CacheId(p.Id)}-{p.Comp}-{p.Tag}.json");
        var prior = History(p.Id, p.Comp).FirstOrDefault(x => x.Tag == p.Tag);
        if (prior != null) { Require(p.Sha == prior.Sha && p.Key == prior.Key, "Release was replaced. Use a new version tag."); return; }
        File.WriteAllText(dest + ".tmp", JsonSerializer.Serialize(p));
        File.Move(dest + ".tmp", dest, true);
    }

    public static async Task<Package> Resolve(int id, bool comp, string tag)
    {
        Require(Rank(tag) > new Version(0, 0), "Invalid release tag.");
        var known = History(id, comp).FirstOrDefault(p => p.Tag == tag);
        if (known != null) return known; return await FromGitHub(id, comp, tag);
    }
    public static async Task<Package> FromGitHub(int id, bool comp, string tag)
    {
        Require(Rank(tag) > new Version(0, 0), "Invalid release tag.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var uri = $"https://api.github.com/repos/D-Rey86/{Games[id].Repo}/releases/tags/{tag}";
        using var result = await http.GetAsync(uri, timeout.Token);
        result.EnsureSuccessStatusCode();
        Require(result.RequestMessage.RequestUri.AbsoluteUri == uri, "Unexpected repository redirect.");
        using var doc = JsonDocument.Parse(await result.Content.ReadAsStringAsync(timeout.Token));
        var found = Asset(id, doc.RootElement, comp);
        Require(found != null && found.Tag == tag, "No valid GitHub player ZIP for this version and variant.");
        return found;
    }
    static bool DirectPath(int id, string rel)
    {
        string[] prefixes = id == 1 ? [@"BepInEx\core\", @"BepInEx\plugins\SupermarketSimulatorVR\", @"dotnet\", @"Docs\", @"ThirdPartyLicenses\"] :
            [@"PC2VR\", @"CheekyFoveatedDLSS\", @"licenses\", @"source\"];
        string[] names = id == 1 ? [".doorstop_version", "winhttp.dll", "doorstop_config.ini", "changelog.txt", "SHA256SUMS.txt", "THIRD-PARTY-NOTICES.md"] :
            ["version.dll", "dxgi.dll", "launch.ps1", "manifest.json", "RELEASE_PREP.md", "THIRD_PARTY.md"];
        return rel is "README.md" or "CHANGELOG.md" or "LICENSE" || names.Contains(rel) || prefixes.Any(prefix => rel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }
    public static Package ValidateStage(Package p, string stage)
    {
        if (p.Id >= BuiltIns) return ValidatePayload(p,stage);
        var root = p.Id == 3 ? Child(stage, Path.GetFileNameWithoutExtension(p.Name)) : stage;
        string key = p.Comp ? CompanionKey : Games[p.Id].Key;
        string main = p.Id switch { 0 when p.Tag.Contains("-test.") => @"Payload\d3d11.dll", 0 or 3 => @"payload\" + key, 2 => @"payload\CulticVR.dll", _ => key };
        string[] items = p.Id switch
        {
            0 => ["Install-Metro2033ReduxVR.ps1", "Uninstall-Metro2033ReduxVR.ps1", "payload-manifest.json", "StoreDiscovery.ps1"],
            1 => ["winhttp.dll", "doorstop_config.ini", @"BepInEx\core\BepInEx.Core.dll", @"BepInEx\plugins\SupermarketSimulatorVR\SupermarketSimulatorVR.OpenXR.dll", @"BepInEx\plugins\SupermarketSimulatorVR\openxr_loader.dll"],
            2 => ["Install CulticVR.exe", @"payload\Manage-CulticVR.ps1", @"payload\dependencies.json"],
            3 => ["Manage-Mod.ps1", "package.json", "dependencies.json"],
            _ => ["dxgi.dll", "launch.ps1", @"PC2VR\openxr_loader.dll", @"PC2VR\pc2vr.ini", @"CheekyFoveatedDLSS\CheekyFoveatedDLSS.ini"]
        };
        foreach (var item in items.Append(main)) Require(File.Exists(Child(root, item)), "Package is missing " + item);
        if (p.Id is 1 or 4)
            foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, path);
                Require(DirectPath(p.Id, rel), "Unrecognized game file in release • " + rel);
            }
        if (p.Id == 0)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Child(root, "payload-manifest.json")));
            Require(doc.RootElement.GetProperty("release").ToString() == MetroRelease(p.Tag), "Wrong Metro release.");
        }
        if (p.Id == 3)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Child(root, "package.json")));
            var r = doc.RootElement;
            Require("v" + r.GetProperty("Version").ToString() == p.Tag && r.GetProperty("Role").ToString() == (p.Comp ? "Companion" : "VR") &&
             r.GetProperty("Plugin").ToString() == Path.GetFileName(key), "Wrong package version or variant.");
        }
        string hash = Hash(Child(root, main));
        Require(p.Key == "" || p.Key == hash, "Player file does not match this release.");
        return p with { Key = hash };
    }
}


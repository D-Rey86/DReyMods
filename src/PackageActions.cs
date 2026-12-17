using System.IO.Compression;
using System.Text;
static partial class Core
{
    // Only the disposable copy is adapted. Keep package integrity, path, loader,
    // native plugin and backup checks. Require game files, independent of build.
    static async Task RunManager(int id, string folder, string game, string action)
    {
        bool cultic = id == 2;
        var script = cultic ? "Manage-CulticVR.ps1" : "Manage-Mod.ps1";
        var source = File.ReadAllText(Child(folder, script));
        string old = cultic ?
            "if ((Get-Sha (Resolve-Target $relative)) -ne $baseline[$relative]) { throw \"Unsupported or modified game build: $relative. No files changed.\" }" :
            "if((Hash (ChildPath $game $binary.Name)) -ne $binary.Value){throw \"Unsupported game build ($($binary.Name)). Expected Steam build $($package.SteamBuild). No files were installed.\"}";
        string presence = cultic ?
            "if (!(Test-Path -LiteralPath (Resolve-Target $relative) -PathType Leaf)) {throw \"Missing game file: $relative\"}" :
            "if (!(Test-Path -LiteralPath (ChildPath $game $binary.Name) -PathType Leaf)) {throw \"Missing game file: $($binary.Name)\"}";
        var adapted = source.Replace(old, presence);
        var name = "DRey-" + Guid.NewGuid().ToString("N") + ".ps1";
        File.WriteAllText(Child(folder, name), adapted, new UTF8Encoding(true));
        await Script(folder, name, "-Action", action, cultic ? "-GameDir" : "-GamePath", game);
    }

    static async Task Cultic(Copy copy, Package pkg, string stage, string action)
    {
        var payload = Child(stage, "payload");
        var root = copy.Root;
        if (action == "Install")
        {
            await RunManager(2, payload, root, "Install"); return;
        }
        if (!copy.Managed)
        {
            ManualCultic(copy,pkg,payload,action);
            return;
        }
        if (action == "Reinstall")
        {
            RepairCultic(root, payload); return;
        }
        await RunManager(2, payload, root, action == "Uninstall" ? "Remove" : "Update");
    }

    static void RepairCultic(string root, string payload)
    {
        using var state = JsonDocument.Parse(File.ReadAllText(Child(root, "CulticVR-install.json")));
        var hashes = state.RootElement.GetProperty("files").EnumerateArray().Where(f => !f.GetProperty("generated").GetBoolean()).ToDictionary(f => f.GetProperty("relative").ToString(), f => f.GetProperty("sha256").ToString().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);
        // Reconstruct missing dependencies only from authenticated archive bytes.
        var sources = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        sources[Games[2].Key] = File.ReadAllBytes(Child(payload, "CulticVR.dll"));
        long total = 0;
        foreach (var file in new[] { "BepInEx_win_x64_5.4.23.5.zip", "uuvr-mono-modern.zip" })
        {
            using var archive = ZipFile.OpenRead(Child(payload, file));
            foreach (var e in archive.Entries)
            {
                if (e.Name.Length == 0) continue;
                var rel = (file.StartsWith("uuvr") ? @"BepInEx\" : "") + e.FullName.Replace('/', '\\');
                Require((total += e.Length) < 128 * 1024 * 1024, "CULTIC dependencies exceed the expected size.");
                using var stream = e.Open(); using var buffer = new MemoryStream(); stream.CopyTo(buffer);
                sources.Add(rel, buffer.ToArray());
            }
        }
        var restore = new List<string>();
        foreach (var (rel, hash) in hashes)
        {
            Require(sources.TryGetValue(rel, out var bytes) && Convert.ToHexString(SHA256.HashData(bytes)) == hash, "Unexpected CULTIC file • " + rel);
            var dest = Child(root, rel);
            if (!File.Exists(dest)) restore.Add(rel);
            else Require(Hash(dest) == hash, "Existing file changed • " + rel);
        }
        var created = new List<string>();
        try
        {
            foreach (var rel in restore)
            {
                var dest = Child(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using (var stream = new FileStream(dest, FileMode.CreateNew)) { created.Add(dest); stream.Write(sources[rel]); }
                Require(Hash(dest) == hashes[rel], "Verification failed • " + rel);
            }
        }
        catch { foreach (var dest in created) File.Delete(dest); throw; }
    }

    public static string PlayTarget(Copy copy)
    {
        Require(copy.Playable, "Choose an available game copy first.");
        if (copy.Id == 0) return Child(copy.Root, Games[0].Key);
        Require(string.IsNullOrEmpty(copy.SteamPath) || copy.Root.Equals(copy.SteamPath, StringComparison.OrdinalIgnoreCase), "Select the Steam-registered copy to launch this game.");
        return "steam://rungameid/" + Games[copy.Id].Steam;
    }
}

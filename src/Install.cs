using System.IO.Compression;
static partial class Core
{
    public const string Receipt = ".DReyMods.json";
    public static string Cache(Package p) => Path.Combine(Data, p.Name);
    public static async Task<string> Fetch(Package p, string local, IProgress<string> progress, CancellationToken cancel)
    {
        var file = Cache(p);
        if (File.Exists(file) && Hash(file) == p.Sha) return file;
        Space(Data, p.Size);
        string temp = file + "." + Guid.NewGuid() + ".part";
        try
        {
            using var remote = local == null ? await http.GetAsync($"{Url(p.Id)}/releases/download/{p.Tag}/{p.Name}", HttpCompletionOption.ResponseHeadersRead, cancel) : null;
            remote?.EnsureSuccessStatusCode(); if (remote != null) Require(remote.RequestMessage.RequestUri.Scheme == "https", "Insecure download.");
            using Stream input = remote == null ? File.OpenRead(local) : await remote.Content.ReadAsStreamAsync(cancel);
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] buf = new byte[131072]; long count = 0; int last = -1;
                while (true)
                {
                    int read = await input.ReadAsync(buf, cancel); if (read == 0) break;
                    count += read; Require(count <= p.Size, "Unexpected package size.");
                    await output.WriteAsync(buf.AsMemory(0, read), cancel);
                    int percent = (int)(count * 100 / p.Size); if (last != percent) { progress?.Report($"Getting {p.Name}   •   {percent}%"); last = percent; }
                }
                Require(count == p.Size, "Incomplete download.");
            }
            Require(Hash(temp) == p.Sha, "Package checksum mismatch. No changes made.");
            File.Move(temp, file, true); return file;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    // Every destination must be a plain file below the selected directory.
    public static string Child(string root, string relative)
    {
        var parts = relative.Replace('/', '\\').Split('\\');
        string path = root;
        Require(!File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint), "Choose a real folder, not a link.");
        foreach (string part in parts)
        {
            Require(part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' ') && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "Invalid package path.");
            path = Path.Combine(path, part);
            try { Require(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint), "Linked path blocked • " + part); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return path;
    }
    static void Space(string root, long amount)
    {
        var volume = new DriveInfo(Path.GetPathRoot(root));
        Require(volume.AvailableFreeSpace > amount + 64L * 1024 * 1024, "Insufficient free space on " + volume.Name);
    }
    public static string Stage(Package pkg, string zip)
    {
        var stage = Directory.CreateDirectory(Path.Combine(Data, "Stage-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using var input = File.OpenRead(zip);
            Require(Convert.ToHexString(SHA256.HashData(input)) == pkg.Sha, "Package changed."); input.Position = 0;
            using var z = new ZipArchive(input); long bytes = 0; Space(Data, z.Entries.Sum(e => e.Length));
            Require(z.Entries.Count <= 16384, "Too many package files.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in z.Entries)
            {
                var rel = e.FullName.Replace('/', '\\').TrimEnd('\\');
                Require(names.Add(rel) && ((e.ExternalAttributes >> 16) & 0xf000) != 0xa000 &&
                    (e.ExternalAttributes & (int)FileAttributes.ReparsePoint)==0, "Duplicate or linked entry.");
                if (e.Name.Length == 0) { Child(stage,rel); continue; }
                Require((bytes += e.Length) < 2500000000L, "Package too large.");
                var dest = Child(stage, e.FullName); Directory.CreateDirectory(Path.GetDirectoryName(dest)); e.ExtractToFile(dest);
            }
            return stage;
        }
        catch { Clean(stage); throw; }
    }
    public static void Clean(string stage)
    {
        if (Path.GetDirectoryName(stage) == Path.GetFullPath(Data) && Regex.IsMatch(Path.GetFileName(stage), "^Stage-[0-9a-f]{32}$")) Directory.Delete(stage, true);
    }
    static bool Ini(string path) => path.Equals(@"PC2VR\pc2vr.ini", StringComparison.OrdinalIgnoreCase) || path.Equals(@"CheekyFoveatedDLSS\CheekyFoveatedDLSS.ini", StringComparison.OrdinalIgnoreCase);
    record Record(string Tag, string Root, string[] Owned);
    // A manually copied release has no receipt. Limit maintenance to matching
    // player files and leave shared loaders, generic documentation and INIs alone.
    static Record Existing(Package pkg, string stage, string root)
    {
        string receipt = Child(root, Receipt);
        if (File.Exists(receipt)) return JsonSerializer.Deserialize<Record>(File.ReadAllText(receipt));
        var key = Games[pkg.Id].Key;
        Require(Hash(Child(root, key)) == pkg.Key, "Mod changed since the scan.");
        var paths = new List<string>();
        foreach (var src in Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(stage, src);
            bool specific = pkg.Id >= BuiltIns ? ModFile(pkg.Id,rel) : pkg.Id == 1 ? rel.StartsWith(@"BepInEx\plugins\SupermarketSimulatorVR\", StringComparison.OrdinalIgnoreCase) :
                rel is "version.dll" or "dxgi.dll" or "launch.ps1" or "manifest.json" || rel.StartsWith(@"PC2VR\") || rel.StartsWith(@"CheekyFoveatedDLSS\");
            if (!specific || Ini(rel)) continue;
            var target = Child(root, rel);
            if (File.Exists(target) && Hash(target) == Hash(src)) paths.Add(rel);
        }
        Require(paths.Contains(key, StringComparer.OrdinalIgnoreCase), "No verified plugin to manage.");
        return new(pkg.Tag, root, paths.ToArray());
    }
    // Direct installs never take ownership of pre-existing bytes. Reconstruct the
    // permitted paths from the verified package, never from a user-editable record.
    public static void Apply(Package pkg, string stage, string root, string action)
    {
        Require(Direct(pkg.Id), "Wrong installer.");
        var receipt = Child(root, Receipt);
        var old = action == "Install" ? null : Existing(pkg, stage, root);
        Require(action == "Install" ? !File.Exists(receipt) : old != null && old.Tag == pkg.Tag && old.Root.Equals(root, StringComparison.OrdinalIgnoreCase), "Missing or mismatched installation record.");
        var owned = new HashSet<string>(old?.Owned ?? [], StringComparer.OrdinalIgnoreCase);
        bool remove = action == "Uninstall";
        bool shared = false;
        bool keepLoader = remove && pkg.Id >= BuiltIns && OtherPlugins(pkg.Id,root);
        if (pkg.Id == 1 && remove)
        {
            var plugins = Child(root, @"BepInEx\plugins");
            shared = Directory.Exists(plugins) && Directory.EnumerateFileSystemEntries(plugins).Any(f => !Path.GetFileName(f).Equals("SupermarketSimulatorVR", StringComparison.OrdinalIgnoreCase));
            var patches = Child(root, @"BepInEx\patchers");
            shared |= Directory.Exists(patches) && Directory.EnumerateFileSystemEntries(patches).Any();
        }
        var changes = new List<(string rel, string src, string dst, string sha)>();
        foreach (string src in Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(stage, src); var dst = Child(root, rel);
            if (keepLoader && !ModFile(pkg.Id,rel)) continue;
            if (remove && (!owned.Contains(rel) || Ini(rel) || shared && !rel.StartsWith(@"BepInEx\plugins\SupermarketSimulatorVR\"))) continue;
            if (Ini(rel) && File.Exists(dst)) continue;
            var digest = Hash(src);
            if (File.Exists(dst))
            {
                if (Hash(dst) != digest)
                {
                    if (remove || (old != null && !owned.Contains(rel) && !Path.HasExtension(rel))) continue;
                    throw new IOException("Existing file differs. Preserved • " + rel);
                }
                if (!remove) continue;
            }
            else if (remove) continue;
            else owned.Add(rel);
            changes.Add((rel, src, dst, digest));
        }
        Require(remove || owned.Contains(Games[pkg.Id].Key), "Existing manual mod detected. Use its original removal guide first.");
        Space(remove ? Data : root, changes.Sum(f => new FileInfo(f.src).Length));
        string recovery = Path.Combine(Data, "Recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(recovery);
        var saved = Path.Combine(recovery, Receipt);
        if (File.Exists(receipt)) File.Copy(receipt, saved); else if (old != null) File.WriteAllText(saved, JsonSerializer.Serialize(old));
        var next = JsonSerializer.Serialize(new Record(pkg.Tag, root, owned.ToArray()));
        File.WriteAllText(Path.Combine(recovery, "operation.json"), JsonSerializer.Serialize(new { root, action, pkg.Name, Files = changes.Select(f => new { f.rel, f.sha }) }));
        var changed = new Stack<(string rel, string src, string dst, string sha)>();
        try
        {
            foreach (var change in changes)
            {
                var dst = Child(root, change.rel);
                if (remove)
                {
                    var backup = Child(recovery, change.rel); Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(dst, backup); Require(Hash(backup) == change.sha && Hash(dst) == change.sha, "File changed during removal."); File.Delete(dst);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.Copy(change.src, dst);
                }
                changed.Push(change);
                if (!remove) Require(Hash(dst) == change.sha, "Failed verification.");
            }
            if (remove) { if (File.Exists(receipt)) File.Delete(receipt); }
            else { var temp = receipt + Guid.NewGuid() + ".tmp"; File.WriteAllText(temp, next); File.Move(temp, receipt, old != null); }
        }
        catch
        {
            foreach (var f in changed)
            {
                if (remove) { if (!File.Exists(f.dst)) File.Copy(Child(recovery, f.rel), f.dst); }
                else if (File.Exists(f.dst) && Hash(f.dst) == f.sha) File.Delete(f.dst);
            }
            throw;
        }
    }
    public static void Idle(int id)
    {
        foreach (string name in (id == 0 ? new[] { Games[0].Exe, Games[0].Key, "MetroVRPractice.exe" } : new[] { Games[id].Exe }))
            Require(Process.GetProcessesByName(Path.GetFileNameWithoutExtension(name)).Length == 0, "Close " + name + " before continuing.");
    }
    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    public static async Task Script(string root, string file, params string[] args)
    {
        bool background = file.StartsWith("DRey-", StringComparison.Ordinal);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = background,
            RedirectStandardError = background,
            RedirectStandardOutput = background
        };
        start.Environment["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
        start.Environment["TEMP"] = Data; start.Environment["TMP"] = Data;
        foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Child(root, file) }.Concat(args)) start.ArgumentList.Add(arg);
        using var child = Process.Start(start);
        var error = background ? child.StandardError.ReadToEndAsync() : Task.FromResult("");
        var output = background ? child.StandardOutput.ReadToEndAsync() : Task.FromResult("");
        await child.WaitForExitAsync(); var stdout = (await output).Trim();
        var message = (await error).Trim();
        if (message.Length == 0 && stdout.Length > 0) message = stdout[Math.Max(0, stdout.Length - 1200)..];
        if (child.ExitCode != 0) throw new IOException(message.Length > 0 ? message[..Math.Min(message.Length, 1200)] : "Installation stopped. Rescan before retrying.");
    }
    internal static async Task MetroMaintenance(Copy c, Package pkg, string action, string stage, CancellationToken token)
    {
        var helper = Directory.CreateDirectory(Path.Combine(Data, "Stage-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            foreach (var name in new[] { "DRey-Metro.ps1", "StoreDiscovery.ps1", "Uninstall-Metro2033ReduxVR.ps1" })
            {
                using var input = typeof(Core).Assembly.GetManifestResourceStream(name);
                using var output = File.Open(Child(helper, name), FileMode.CreateNew, FileAccess.Write);
                input.CopyTo(output);
            }
            token.ThrowIfCancellationRequested();
            Idle(0);
            Require(c.Id == 0 && c.Maintain && Inspect(0, c.Root) == c, "Metro installation changed. Rescan first.");
            await Script(helper, "DRey-Metro.ps1", "-Action", action, "-GamePath", c.Root,
                "-Expected", c.Tag, "-Target", pkg.Tag, "-PackagePath", stage ?? helper);
        }
        finally { Clean(helper); }
    }
    public static async Task Execute(Copy c, Package pkg, string action, string local, IProgress<string> progress, CancellationToken token)
    {
        int i = c.Id; Idle(i);
        Require(pkg.Id == i && c.Ready && (action == "Install" ? c.Tag == "" : action == "Verify" ? i == 0 : c.Maintain && c.Companion == pkg.Comp), "Action unavailable for this copy.");
        if (i == 0 && action is not ("Install" or "Verify"))
        {
            Require(action == "Update" ? Rank(pkg.Tag) > Rank(c.Tag) :
                action is "Reinstall" or "Uninstall" && pkg.Tag == c.Tag, "Invalid Metro release selection.");
            if (action == "Uninstall")
            {
                progress.Report("Backing up and removing Metro VR…");
                if (c.ManualMetro)
                {
                    if (MetroVersions.Value.ContainsKey(c.Tag)) MetroFilesOnly(c,pkg,null,null,action);
                    else
                    {
                        var source = Stage(pkg,await Fetch(pkg,local,progress,token));
                        try { MetroFilesOnly(c,ValidateStage(pkg,source),source,null,action); }
                        finally { Clean(source); }
                    }
                }
                else await MetroMaintenance(c, pkg, action, null, token);
                Require(Inspect(0, c.Root).Tag == "", "Metro removal was not confirmed.");
                return;
            }
        }
        var zip = await Fetch(pkg, local, progress, token); token.ThrowIfCancellationRequested();
        progress.Report("Verifying package and game files…");
        Package previous = null;
        if (action == "Update" && Direct(i))
        {
            previous = History(i, false).Single(x => x.Tag == c.Tag);
            await Fetch(previous, null, progress, token);
        }
        var stage = Stage(pkg, zip);
        try
        {
            token.ThrowIfCancellationRequested(); Idle(i);
            Require(Inspect(i, c.Root) == c, "Game files changed. Rescan before continuing."); pkg = ValidateStage(pkg, stage);
            if (action == "Verify")
            {
                Require(i == 0 && Hash(Child(c.Root, Games[i].Key)) == pkg.Key, "Installed launcher differs from this GitHub release.");
                Remember(pkg); return;
            }
            Remember(pkg);
            if (action != "Uninstall") Space(c.Root, Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).Sum(p => new FileInfo(p).Length));
            progress.Report("Waiting for installation to finish…");
            switch (i)
            {
                case 0:
                    if (action == "Install")
                    {
#if TEST
                        File.Copy(Child(stage, "Install-Metro2033ReduxVR.ps1"), Child(stage, "DRey-Install.ps1"));
                        if (pkg.Tag=="v0.1.0-test.1") await Script(stage,"DRey-Install.ps1","-GamePath",c.Root,"-NonInteractive");
                        else await Script(stage, "DRey-Install.ps1", "-GamePath", c.Root, "-NonInteractive", "-UserConfigPath", TestConfig);
#else
                        await Script(stage, "Install-Metro2033ReduxVR.ps1", "-GamePath", c.Root);
#endif
                    }
                    else if (c.ManualMetro || action == "Reinstall" && Rank(c.Tag) < Rank("v0.1.0-beta.8"))
                    {
                        string prior = null;
                        try
                        {
                            if (action == "Update" && !MetroVersions.Value.ContainsKey(c.Tag))
                            {
                                var old = History(0,false).Single(x=>x.Tag==c.Tag);
                                prior = Stage(old,await Fetch(old,null,progress,token));
                                ValidateStage(old,prior);
                            }
                            token.ThrowIfCancellationRequested();
                            MetroFilesOnly(c,pkg,stage,prior,action);
                        }
                        finally { if (prior != null) Clean(prior); }
                    }
                    else await MetroMaintenance(c, pkg, action, stage, token);
                    break;
                case 2: await Cultic(c, pkg, stage, action); break;
                case 3:
                    if (pkg.Tag == "v1.0.0" && action == "Reinstall")
                        await RepairGuyOriginal(c,pkg,stage,local,progress,token);
                    else await RunManager(3, Child(stage, Path.GetFileNameWithoutExtension(pkg.Name)), c.Root, action == "Uninstall" ? "Uninstall" : "Install");
                    break;
                default: if (previous != null) Upgrade(previous, pkg, stage, c.Root); else Apply(pkg, Payload(pkg,stage), c.Root, action); break;
            }
            var post = Inspect(i, c.Root);
            Require(action == "Uninstall" ? post.Tag == "" : (post.Managed || post.ManualMetro || (i is 2 or 3) && !c.Managed && action != "Install") && post.Tag == pkg.Tag && post.Companion == pkg.Comp, "Requested result not confirmed. Check the selected copy and installer messages.");
        }
        finally { Clean(stage); }
    }
}







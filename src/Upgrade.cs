static partial class Core
{
    record Edit(string Rel, string From, string To, string Source);
    // Only replace files proven to be ours by both the old receipt and the
    // verified old ZIP. Both archives remain available for offline recovery.
    public static void Upgrade(Package previous, Package target, string stage, string root)
    {
        Require(previous.Id == target.Id && Direct(target.Id) && Rank(previous.Tag) < Rank(target.Tag), "Invalid upgrade.");
        var oldRoot = Stage(previous, Cache(previous));
        try
        {
            ValidateStage(previous, oldRoot);
            ValidateStage(target, stage);
            var oldStage=Payload(previous,oldRoot);
            stage=Payload(target,stage);
            var receipt = Child(root, Receipt);
            var prior = Existing(previous, oldStage, root);
            Require(prior.Tag == previous.Tag && prior.Root.Equals(root, StringComparison.OrdinalIgnoreCase), "Wrong game installation.");
            var owned = prior.Owned.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var edits = new List<Edit>();
            var files = Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(stage, f));
            var paths = files.Union(Directory.EnumerateFiles(oldStage, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(oldStage, f)), StringComparer.OrdinalIgnoreCase);
            bool shared = false;
            bool keepLoader=previous.Id>=BuiltIns && OtherPlugins(previous.Id,root);
            if (previous.Id == 1)
            {
                var plugins = Child(root, @"BepInEx\plugins");
                var patches = Child(root, @"BepInEx\patchers");
                shared = Directory.Exists(plugins) && Directory.EnumerateFileSystemEntries(plugins).Any(f => !Path.GetFileName(f).Equals("SupermarketSimulatorVR", StringComparison.OrdinalIgnoreCase))
                    || Directory.Exists(patches) && Directory.EnumerateFileSystemEntries(patches).Any();
            }
            foreach (var rel in paths)
            {
                var before = Child(oldStage, rel); var after = Child(stage, rel); var dst = Child(root, rel);
                bool mine = owned.Contains(rel) && File.Exists(before);
                if (!mine && File.Exists(Child(root, rel)) && (rel.EndsWith(".md") || rel.EndsWith(".txt") || rel == "LICENSE" || rel.StartsWith(@"source\") || rel.StartsWith(@"licenses\"))) continue;
                if (!mine && !File.Exists(after)) continue;
                if (Ini(rel) && File.Exists(dst)) { if (mine) next.Add(rel); continue; }
                var want = File.Exists(after) ? Hash(after) : null;
                var have = File.Exists(dst) ? Hash(dst) : null;
                if (have == want) { if (mine && have != null) next.Add(rel); continue; }
                Require(have == null || mine && have == Hash(before), "Existing file differs. No changes made • " + rel);
                Require(!keepLoader || ModFile(previous.Id,rel), "Another plugin may use this dependency. Check compatibility before updating "+rel);
                if (shared && (rel.StartsWith(@"dotnet\") || rel.StartsWith(@"BepInEx\core\") || rel is "winhttp.dll" or "doorstop_config.ini" or ".doorstop_version"))
                    throw new IOException("Another plugin uses this loader. Check compatibility before updating " + rel);
                if (want != null) next.Add(rel);
                edits.Add(new(rel, have, want, after));
            }
            Require(next.Contains(Games[target.Id].Key), "No verified mod ownership.");
            var pending = receipt + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(pending, JsonSerializer.Serialize(new Record(target.Tag, root, next.ToArray())));
                CommitFiles(root, Games[target.Id].Key, edits, previous.Tag, target.Name, () =>
                {
                    Require(Hash(Child(root, Games[target.Id].Key)) == target.Key, "Mod verification failed.");
                    File.Move(pending, receipt, true);
                }, prior);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }
        finally { Clean(oldRoot); }
    }

    // All originals are backed up and verified before the first change.
    static void CommitFiles(string root, string key, List<Edit> edits, string tag, string name, Action finish, Record prior = null)
    {
        var receipt = Child(root, Receipt);
        Space(Data, edits.Where(e => e.From != null).Sum(e => new FileInfo(Child(root, e.Rel)).Length));
        var backup = Directory.CreateDirectory(Path.Combine(Data, "Recovery-" + Guid.NewGuid().ToString("N"))).FullName;
        if (prior != null && File.Exists(receipt)) File.Copy(receipt, Child(backup, Receipt)); else if (prior != null) File.WriteAllText(Child(backup, Receipt), JsonSerializer.Serialize(prior));
        File.WriteAllText(Child(backup, "operation.json"), JsonSerializer.Serialize(new { root, tag, name, edits }));
        foreach (var e in edits.Where(e => e.From != null))
        {
            var copy = Child(backup, e.Rel);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)); File.Copy(Child(root, e.Rel), copy);
            Require(Hash(copy) == e.From, "Backup verification failed.");
        }
        var applied = new Stack<Edit>();
        try
        {
            foreach (var e in edits.OrderBy(e => e.Rel.Equals(key, StringComparison.OrdinalIgnoreCase)))
            {
                var dest = Child(root, e.Rel);
                Require((File.Exists(dest) ? Hash(dest) : null) == e.From, "File changed during update • " + e.Rel);
                if (e.To == null) File.Delete(dest);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.Copy(e.Source, tmp); Require(Hash(tmp) == e.To, "Copy failed • " + e.Rel);
                        File.Move(tmp, dest, e.From != null);
                    }
                    finally { if (File.Exists(tmp)) File.Delete(tmp); }
                }
                applied.Push(e);
                if (e.To != null) Require(Hash(dest) == e.To, "Verification failed • " + e.Rel);
            }
            finish();
        }
        catch (Exception error)
        {
            var conflicts = new List<string>();
            foreach (var e in applied) try
                {
                    var dest = Child(root, e.Rel);
                    if ((File.Exists(dest) ? Hash(dest) : null) != e.To) { conflicts.Add(e.Rel); continue; }
                    if (e.From == null) File.Delete(dest);
                    else File.Copy(Child(backup, e.Rel), dest, true);
                }
                catch { conflicts.Add(e.Rel); }
            if (conflicts.Count > 0) throw new IOException("Recovery required • " + backup, error);
            throw;
        }
    }
}

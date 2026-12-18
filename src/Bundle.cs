static partial class Core
{
    public record IncludedMod(Package Package, string File, bool Vest = false);
    record BundleInfo(string Repository, string Tag, bool Companion, string Name, string Sha256, long Size, bool Vest = false);

    // A bundle is a separate distribution. Its inner player ZIP is exactly the
    // asset served by GitHub. No installer is run during discovery or validation.
    public static IncludedMod ReadBundle(string root)
    {
        var folder = Child(root,"Included");
        if (!Directory.Exists(folder)) return null;
        LoadFeedFile(Child(folder,"games.json"));
        var path = Child(folder,"package.json");
        Require(new FileInfo(path).Length is > 0 and < 8192, "Invalid bundle manifest.");
        var info = JsonSerializer.Deserialize<BundleInfo>(File.ReadAllText(path));
        int id = Array.FindIndex(Games,g=>g.Repo==info?.Repository);
        Require(id >= 0 && (id == 3 || !info.Companion), "Unknown included mod or variant.");
        var tag = info.Tag;
        Require((id >= BuiltIns ? Stable(tag) : Rank(tag) >= Rank(Current(id,info.Companion).Tag)) &&
            (!tag.Contains('-') || (id is 0 or 4 && tag.Contains("-beta."))) &&
            info.Name == AssetName(id,tag,info.Companion), "Unsupported version or filename in bundle.");
        var zip = Child(folder,info.Name);
        Require(info.Size is > 0 and < 1073741824 && new FileInfo(zip).Length == info.Size &&
            Regex.IsMatch(info.Sha256 ?? "",@"\A[A-F0-9]{64}\z"), "Incomplete included player ZIP.");
        var old = History(id,info.Companion).FirstOrDefault(p=>p.Tag==tag);
        Require(id < BuiltIns || old != null, "Missing catalog release.");
        Require(old == null || old.Sha==info.Sha256 && old.Size==info.Size, "This version already has a different ZIP. Use a new tag.");
        return new(old ?? new Package(id,tag,info.Companion,info.Name,info.Sha256,"",info.Size,false),zip,info.Vest && !info.Companion);
    }

    public static string BundleAction(Copy c, Package p)
    {
        if (p==null || p.Id!=c.Id) return null;
        if (c.Tag=="") return "Install";
        if (!c.Maintain || p.Comp!=c.Companion) return null;
        if (p.Tag==c.Tag) return "Reinstall";
        return Rank(p.Tag)>Rank(c.Tag) ? "Update" : null;
    }

    // Packaging preflight uses a clean, extracted release. Refuse to touch a
    // player's existing Data directory. Exit 0 only after full archive checks.
    public static int VerifyBundle()
    {
        if (Directory.Exists(Data)) return 2;
        Data=Path.Combine(AppContext.BaseDirectory,"Verify-"+Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Data);
            var item=ReadBundle(AppContext.BaseDirectory);
            Require(item!=null,"Missing included mod.");
            var stage=Stage(item.Package,item.File);
            try { ValidateStage(item.Package,stage); }
            finally { Clean(stage); }
            return 0;
        }
        catch { return 3; }
        finally { if (Directory.Exists(Data)) Directory.Delete(Data); }
    }
}

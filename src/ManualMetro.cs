using System.IO.Compression;

static partial class Core
{
    record MetroBuild(string Release, Dictionary<string,string> Files);
    static readonly Lazy<Dictionary<string,MetroBuild>> MetroVersions = new(() =>
    {
        using var zip = new GZipStream(typeof(Core).Assembly.GetManifestResourceStream("metro.gz"), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Dictionary<string,MetroBuild>>(zip);
    });
    public static bool IndexedMetro(string tag) => MetroVersions.Value.ContainsKey(tag);
    static string MetroRelease(string tag) => MetroVersions.Value.GetValueOrDefault(tag)?.Release ?? "Metro2033ReduxVR-" + tag;
    static Dictionary<string,string> ReadMetroFiles(JsonElement r) => r.GetProperty("files").EnumerateArray().ToDictionary(
        x => x.GetProperty("path").GetString().Replace('/','\\'), x => x.GetProperty("sha256").GetString().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);

    static Copy InspectMetro(string root, string gameHash, string block, string launcher, string receipt)
    {
        var versions = MetroVersions.Value;
        var key = Games[0].Key;
        var dll = Child(root, "d3d11.dll");
        string Digest(string path) => File.Exists(path) ? Hash(path) : "";
        var main = Digest(dll);
        var known = History(0,false).ToArray();
        bool playable = block == "" && known.Any(p => !p.Tag.Contains("-test.") && p.Key == launcher);
        Copy Result(string tag, bool managed = false, bool manual = false) =>
            new(0,root,tag,false,managed,block,Steam[0],playable,false,manual);
        if (File.Exists(receipt))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(receipt));
            var r = doc.RootElement;
            var release = r.GetProperty("release").GetString();
            var tag = versions.FirstOrDefault(x => x.Value.Release == release).Key ??
                (release.StartsWith("Metro2033ReduxVR-v", StringComparison.Ordinal) ? release["Metro2033ReduxVR-".Length..] : "");
            if (Rank(tag) <= new Version(0,0) || r.GetProperty("product").GetString() != "Metro2033ReduxVR" ||
                !root.Equals(r.GetProperty("gamePath").GetString(), StringComparison.OrdinalIgnoreCase) ||
                !gameHash.Equals(r.GetProperty("gameExeSha256").GetString(), StringComparison.OrdinalIgnoreCase)) return Result("Unknown");
            var files = ReadMetroFiles(r);
            if (versions.TryGetValue(tag,out var build) && (files.Count != build.Files.Count ||
                !build.Files.All(x=>files.GetValueOrDefault(x.Key)==x.Value))) return Result("Unknown");
            bool test = tag.Contains("-test.");
            var identity = test ? main : launcher;
            if (identity == "" || files.GetValueOrDefault(test ? "d3d11.dll" : key) != identity ||
                (test && launcher != "") || (main != "" && files.GetValueOrDefault("d3d11.dll") != main)) return Result("Unknown");
            return Result(tag, known.Any(p => p.Tag == tag && p.Key == identity));
        }
        if (launcher == "" && main == "") return Result("");
        // Beta 2 through 4 reuse one launcher. Tests 1 and 2 reuse d3d11.dll.
        var matches = versions.Where(pair => pair.Value.Files["d3d11.dll"] == main &&
            pair.Value.Files.GetValueOrDefault(key,"") == launcher).ToArray();
        if (matches.Length > 1)
        {
            var ini = Digest(Child(root,"d3dx.ini"));
            matches = matches.Where(x=>x.Value.Files["d3dx.ini"]==ini).ToArray();
        }
        if (matches.Length == 1) return Result(matches[0].Key,manual:true);
        var learned = known.Where(p=>!versions.ContainsKey(p.Tag) && p.Key==launcher).ToArray();
        if (learned.Length == 1 && main != "") return Result(learned[0].Tag,manual:true);
        return Result("Unknown");
    }

    static Dictionary<string,string> MetroFiles(Package pkg,string stage)
    {
        if (MetroVersions.Value.TryGetValue(pkg.Tag,out var v)) return new(v.Files,StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(File.ReadAllText(Child(stage,"payload-manifest.json")));
        return ReadMetroFiles(doc.RootElement);
    }

    // Manual setups have no evidence of what was present before installation.
    // Never invent a backup path or make a standalone installer receipt.
    static void MetroFilesOnly(Copy copy, Package target, string stage, string oldStage, string action)
    {
        using var gate = new Mutex(false,@"Local\Metro2033ReduxVR.Maintenance",out var first);
        Require(first,"Metro maintenance is already running.");
        var previous = History(0,false).Single(x=>x.Tag==copy.Tag);
        var old = MetroFiles(previous,oldStage ?? stage);
        bool remove = action == "Uninstall";
        var next = remove ? new Dictionary<string,string>() : MetroFiles(target,stage);
        var edits = new List<Edit>();
        foreach (var rel in old.Keys.Union(next.Keys,StringComparer.OrdinalIgnoreCase))
        {
            string path = Child(copy.Root,rel);
            var have = File.Exists(path) ? Hash(path) : null;
            var before = old.GetValueOrDefault(rel);
            var want = next.GetValueOrDefault(rel);
            if (have != null && rel.Equals(@"MetroOFXR\ofxr_bridge.ini",StringComparison.OrdinalIgnoreCase) && have != before) continue;
            if (have == want) continue;
            Require(have == null || have == before,"Preserved a conflicting file • " + rel);
            var src = want == null ? null : Child(stage,@"Payload\" + rel);
            if (src != null) Require(Hash(src)==want,"Metro payload mismatch • "+rel);
            edits.Add(new(rel,have,want,src));
        }
        Idle(0);
        Require(Inspect(0,copy.Root)==copy,"Metro files changed. Rescan first.");
        CommitFiles(copy.Root,"d3d11.dll",edits,copy.Tag,action+" "+target.Tag,()=>
        {
            var post=Inspect(0,copy.Root);
            Require(post.Tag==(remove ? "" : target.Tag) && (remove || post.Maintain),"Metro file verification failed.");
        });
    }
}

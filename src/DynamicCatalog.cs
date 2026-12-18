using System.Text.Json.Serialization;

static partial class Core
{
    internal const int BuiltIns = 5;
    const string Feed = "https://raw.githubusercontent.com/D-Rey86/DReyMods/main/catalog/games.json";
    const int CatalogLimit = 1024 * 1024;
    internal record Edition(string Tag, string Sha, string Key, long Size);
    internal record Listing(string Repo, string Name, int Steam, string Exe, string Key,
        string Requirements, string Info, Edition[] Releases);
    internal record GameFeed(int Schema, Listing[] Games);
    static Listing[] extra = [];
    static string SavedFeed => Path.Combine(Data,"games.json");
    internal static string CacheId(int i) => i < BuiltIns ? i.ToString() : "game-" + Games[i].Repo;
    internal static bool Direct(int i) => i is 1 or 4 || i >= BuiltIns;
    static string Payload(Package p,string stage) => p.Id < BuiltIns ? stage : Child(stage,"payload");
    static bool Plain(string s,int max) => !string.IsNullOrWhiteSpace(s) && s.Length<=max && !s.Any(char.IsControl);
    static bool Digest(string s) => Regex.IsMatch(s ?? "",@"\A[A-F0-9]{64}\z");
    static bool SafePart(string s) => Regex.IsMatch(s,@"\A[A-Za-z0-9_.+() -]{1,100}\z") &&
        s.Trim()==s && !s.EndsWith('.') && !Regex.IsMatch(s,@"^(CON|AUX|PRN|NUL|LPT\d|COM\d)(\.|$)",RegexOptions.IgnoreCase);
    static bool SafePayload(string path) => path.Split('\\').All(SafePart) &&
        !Regex.IsMatch(path,@"(^|\\)(\.DReyMods\.json|operation\.json)$|\.(exe|bat|cmd|ps1|vbs|js|lnk|url|msi|scr|com)$",RegexOptions.IgnoreCase);

    internal static async Task<byte[]> DownloadFeed()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response=await http.GetAsync(Feed,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        response.EnsureSuccessStatusCode();
        Require(response.RequestMessage.RequestUri.AbsoluteUri==Feed,"Unexpected catalog redirect.");
        await response.Content.LoadIntoBufferAsync(CatalogLimit,timeout.Token);
        return await response.Content.ReadAsByteArrayAsync(timeout.Token);
    }

    // Validate the entire candidate before changing any live state. A repo keeps its
    // slot within a session. Disk keys use the repo name, never the incoming order.
    internal static bool MergeFeed(byte[] bytes,bool save)
    {
        Require(bytes.Length<=CatalogLimit,"Catalog too large.");
        var feed=JsonSerializer.Deserialize<GameFeed>(bytes,new JsonSerializerOptions {
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow });
        Require(feed?.Schema==1 && feed.Games is { Length: <= 100 },"Unsupported catalog.");
        var next=extra.ToList();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var g in feed.Games)
        {
            Require(g!=null && Regex.IsMatch(g.Repo??"", @"\A[A-Za-z][A-Za-z0-9_-]{1,63}\z") && seen.Add(g.Repo) &&
                Plain(g.Name,64) && g.Steam>0 && Plain(g.Exe,100) && SafePart(g.Exe) && g.Exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) &&
                Plain(g.Key,200) && !g.Key.Contains('\\') && SafePayload(g.Key.Replace('/','\\')) && g.Key.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) &&
                Plain(g.Requirements,120) && Plain(g.Info,320) && g.Releases is { Length: >0 and <=500 },"Invalid game listing.");
            int index=next.FindIndex(x=>x.Repo.Equals(g.Repo,StringComparison.OrdinalIgnoreCase));
            var previous=index<0?null:next[index];
            Require(!Games.Take(BuiltIns).Any(x=>x.Steam==g.Steam || x.Repo.Equals(g.Repo,StringComparison.OrdinalIgnoreCase)) &&
                !next.Any(x=>x.Steam==g.Steam && x!=previous) && (previous==null ||
                previous.Repo==g.Repo && previous.Steam==g.Steam && previous.Exe==g.Exe && previous.Key==g.Key),"Conflicting game identity.");
            var versions=(previous?.Releases??[]).ToDictionary(v=>v.Tag);
            var tags=new HashSet<string>();
            foreach(var v in g.Releases)
            {
                Require(v!=null && Stable(v.Tag) && tags.Add(v.Tag) && Digest(v.Key) && Digest(v.Sha) && v.Size is >0 and <1073741824 &&
                    (!versions.TryGetValue(v.Tag,out var old)||old==v),"Invalid or replaced game release.");
                versions[v.Tag]=v;
            }
            Require(versions.Count<=500 && versions.Values.Select(x=>x.Key).Distinct().Count()==versions.Count,"Use a unique plugin DLL per release.");
            var merged=g with { Releases=versions.Values.OrderByDescending(v=>Rank(v.Tag)).ToArray() };
            if(index<0) next.Add(merged); else next[index]=merged;
        }
        Require(next.Count<=100,"Too many games.");
        var all=next.ToArray();
        var encoded=JsonSerializer.SerializeToUtf8Bytes(new GameFeed(1,all));
        Require(encoded.Length<=CatalogLimit,"Combined catalog too large.");
        if(save)
        {
            string temp=SavedFeed+".tmp";
            File.WriteAllBytes(temp,encoded);
            File.Move(temp,SavedFeed,true);
        }
        if(JsonSerializer.Serialize(extra)==JsonSerializer.Serialize(all)) return false;
        extra=all;
        Games=Games.Take(BuiltIns).Concat(all.Select(g=>new Game(g.Name,g.Repo,g.Steam,g.Exe,g.Key.Replace('/','\\'),g.Requirements,g.Info))).ToArray();
        Catalog=Catalog.Where(p=>p.Id<BuiltIns).Concat(all.SelectMany((g,j)=>g.Releases.Select((v,k)=>
            new Package(j+BuiltIns,v.Tag,false,g.Repo+"-"+v.Tag+".zip",v.Sha,v.Key,v.Size,k==0)))).ToArray();
        Array.Resize(ref Steam,Games.Length); Array.Resize(ref Live,Games.Length);
        Array.Resize(ref Latest,Games.Length); Array.Resize(ref VestTags,Games.Length);
        for(int i=BuiltIns;i<Games.Length;i++)
        {
            Steam[i]??="";
            if(Rank(Latest[i])<Rank(Current(i).Tag)) Latest[i]=Current(i).Tag;
        }
        return true;
    }
    internal static void LoadFeedFile(string file)
    {
        if(!File.Exists(file)) return;
        Require(new FileInfo(file).Length<=CatalogLimit,"Catalog too large.");
        MergeFeed(File.ReadAllBytes(file),false);
    }
    internal static void LoadSavedFeed() => LoadFeedFile(SavedFeed);
    static bool ModFile(int id,string rel) =>
        rel.Equals(Games[id].Key,StringComparison.OrdinalIgnoreCase) ||
        rel.StartsWith(Games[id].Repo+@"\",StringComparison.OrdinalIgnoreCase) ||
        rel.StartsWith(@"BepInEx\plugins\"+Games[id].Repo+@"\",StringComparison.OrdinalIgnoreCase);

    // A second plugin may depend on the same loader even if we originally installed it.
    static bool OtherPlugins(int id,string root)
    {
        var plugins=Child(root,@"BepInEx\plugins");
        var patches=Child(root,@"BepInEx\patchers");
        return Directory.Exists(plugins) && Directory.EnumerateFileSystemEntries(plugins).Any(p=>
            !Path.GetFileName(p).Equals(Games[id].Repo,StringComparison.OrdinalIgnoreCase) &&
            !Path.GetRelativePath(root,p).Equals(Games[id].Key,StringComparison.OrdinalIgnoreCase)) ||
            Directory.Exists(patches) && Directory.EnumerateFileSystemEntries(patches).Any();
    }

    static Package ValidatePayload(Package pkg,string stage)
    {
        var folder=Payload(pkg,stage);
        Require(File.Exists(Child(stage,"README.md")) && Directory.Exists(folder),"Missing README.md or payload.");
        foreach(var path in Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories))
            Require(SafePayload(Path.GetRelativePath(folder,path)),"Unsupported payload file.");
        var hash=Hash(Child(folder,Games[pkg.Id].Key));
        Require(pkg.Key=="" || hash==pkg.Key,"Plugin checksum mismatch.");
        Require(!History(pkg.Id,false).Any(p=>p.Key==hash && p.Tag!=pkg.Tag),"Ambiguous plugin version.");
        return pkg with {Key=hash};
    }
}

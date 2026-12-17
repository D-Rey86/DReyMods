using System.Reflection;
using System.IO.Compression;

static partial class Core
{
    public const string LauncherRepo = "https://github.com/D-Rey86/DReyMods";
    const string LauncherApi = "https://api.github.com/repos/D-Rey86/DReyMods/releases/latest";
    internal const string SingleLauncher = @"Local\DReyModsLauncher";
    internal static string LauncherTag => "v" + typeof(Core).Assembly.GetName().Version.ToString(3);
    const string Inventory = "LauncherFiles.json";
    const string AppExe = "DReyMods.exe";
    const string AppFolder = "D-Rey Mods";
    static string AppRoot => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    internal record Offer(string Tag, string Name, long Size, string Sha)
    {
        internal string Url => $"{LauncherRepo}/releases/download/{Tag}/{Name}";
    }
    static bool Stable(string tag) => Regex.IsMatch(tag ?? "",@"\Av(?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4})\z");
    internal static Offer ParseOffer(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()) return null;
        var tag = r.GetProperty("tag_name").GetString();
        Require(Stable(tag), "Invalid launcher release version.");
        string name = $"D-Rey-Mods-{tag}-win-x64.zip";
        var files = r.GetProperty("assets").EnumerateArray().Where(a=>a.GetProperty("name").GetString()==name).ToArray();
        Require(files.Length==1, "Missing or ambiguous launcher ZIP.");
        var asset = files[0];
        var digest = asset.GetProperty("digest").GetString();
        Require(Regex.IsMatch(digest ?? "",@"\Asha256:[a-f0-9]{64}\z"), "Launcher checksum unavailable.");
        var offer = new Offer(tag,name,asset.GetProperty("size").GetInt64(),digest[7..].ToUpperInvariant());
        Require(offer.Size is >0 and <= 268435456 && asset.GetProperty("state").GetString()=="uploaded"
            && asset.GetProperty("browser_download_url").GetString()==offer.Url,"Unexpected launcher download.");
        return offer;
    }

    internal static async Task<Offer> LatestLauncher(CancellationToken token=default)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var reply=await http.GetAsync(LauncherApi,timeout.Token);
        reply.EnsureSuccessStatusCode();
        Require(reply.RequestMessage.RequestUri.AbsoluteUri==LauncherApi,"Unexpected launcher repository redirect.");
        return ParseOffer(await reply.Content.ReadAsStringAsync(timeout.Token));
    }

    internal static async Task<string> PrepareLauncher(Offer offer,IProgress<string> progress,CancellationToken token)
    {
        Require(offer==await LatestLauncher(token) && Rank(offer.Tag)>Rank(LauncherTag),
            "Release changed. Check for updates again.");
        var file=Child(Data,"Launcher-"+Guid.NewGuid().ToString("N")+".zip");
        Space(Data,offer.Size+512L*1024*1024);
        try
        {
            using var reply=await http.GetAsync(offer.Url,HttpCompletionOption.ResponseHeadersRead,token);
            reply.EnsureSuccessStatusCode();
            var uri=reply.RequestMessage.RequestUri;
            Require(uri.Scheme=="https" && uri.IsDefaultPort && (uri.Host=="github.com" || uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)),
                "Unexpected launcher download host.");
            using var stream=await reply.Content.ReadAsStreamAsync(token);
            using (var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))
            {
                var buf=new byte[131072]; long total=0; int last=-1;
                while (true)
                {
                    int n=await stream.ReadAsync(buf,token);
                    if(n==0) break;
                    total+=n;
                    Require(total<=offer.Size,"Unexpected download size.");
                    await output.WriteAsync(buf.AsMemory(0,n),token);
                    int percent=(int)(total*100/offer.Size);
                    if(percent!=last) { progress?.Report($"Downloading D-Rey Mods {offer.Tag}   •   {percent}%"); last=percent; }
                }
                Require(total==offer.Size,"Incomplete launcher download.");
            }
            progress?.Report("Verifying launcher files…");
            token.ThrowIfCancellationRequested();
            return StageLauncher(offer,file);
        }
        finally { if(File.Exists(file)) File.Delete(file); }
    }

    internal static string StageLauncher(Offer offer,string zip)
    {
        Require(new FileInfo(zip).Length==offer.Size,"Incomplete launcher ZIP.");
        using (var archive=ZipFile.OpenRead(zip))
        {
            Require(archive.Entries.Count<=4096 && archive.Entries.Sum(e=>e.Length)<=512L*1024*1024 &&
                archive.Entries.All(e=>e.FullName.StartsWith(AppFolder+"/",StringComparison.Ordinal) && e.Length>0),
                "Unexpected launcher archive layout.");
        }
        var stage=Stage(new Package(-1,offer.Tag,false,offer.Name,offer.Sha,"",offer.Size,false),zip);
        try
        {
            var folder=Child(stage,AppFolder);
            var files=CheckInventory(folder,offer.Tag);
            Require(Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Count()==files.Count,
                "Unexpected extra files in launcher.");
            return stage;
        }
        catch { Clean(stage); throw; }
    }

    // The inventory is generated from a clean publish. Never enumerate a player's
    // game or personal data as part of the set of files to replace.
    static Dictionary<string,string> CheckInventory(string folder,string tag)
    {
        var path=Child(folder,Inventory);
        Require(new FileInfo(path).Length is >0 and < 1048576, "Invalid launcher inventory.");
        var bytes=File.ReadAllBytes(path);
        using var doc=JsonDocument.Parse(bytes);
        var root=doc.RootElement;
        Require(Stable(tag) && root.GetProperty("Tag").GetString()==tag,"Launcher version mismatch.");
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in root.GetProperty("Files").EnumerateObject())
        {
            var rel=pair.Name.Replace('/','\\');
            Require(Regex.IsMatch(rel,@"\A(?:[a-zA-Z0-9_.-]+\.dll|createdump\.exe|DReyMods\.(?:exe|runtimeconfig\.json|deps\.json)|(?:LICENSE|NOTICES|START-HERE)\.txt|(?:Licenses|Metro)\\[\w.-]+\.txt|Source\\D-Rey-Mods-v[\d.]+-source\.zip|[a-z]{2}(?:-[A-Za-z]+)?\\[\w.-]+\.resources\.dll)\z"),
                "Unrecognized launcher file • "+rel);
            var digest=pair.Value.GetString();
            Require(files.TryAdd(rel,digest) && Hash(Child(folder,rel))==digest,"Modified or damaged launcher file • "+rel);
        }
        foreach(var rel in new[]{AppExe,"DReyMods.dll","DReyMods.deps.json","DReyMods.runtimeconfig.json","coreclr.dll","PresentationFramework.dll","LICENSE.txt","NOTICES.txt","START-HERE.txt",@"Source\D-Rey-Mods-"+tag+"-source.zip"})
            Require(files.ContainsKey(rel),"Incomplete launcher • "+rel);
        Require("v"+AssemblyName.GetAssemblyName(Child(folder,"DReyMods.dll")).Version.ToString(3)==tag,"Wrong launcher binary.");
        files.Add(Inventory,Convert.ToHexString(SHA256.HashData(bytes)));
        return files;
    }

    internal static void ApplyLauncher(string root,string current,string next,string target,Action verify)
    {
        Require(Rank(target)>Rank(current),"Refusing to downgrade the launcher.");
        var old=CheckInventory(root,current);
        var fresh=CheckInventory(next,target);
        var edits=new List<Edit>();
        foreach(var rel in old.Keys.Union(fresh.Keys,StringComparer.OrdinalIgnoreCase))
        {
            var from=old.GetValueOrDefault(rel);
            var to=fresh.GetValueOrDefault(rel);
            if(from==to) continue;
            if(from==null) Require(!File.Exists(Child(root,rel)),"Existing file conflict • "+rel);
            edits.Add(new(rel,from,to,to==null?null:Child(next,rel)));
        }
        CommitFiles(root,Inventory,edits,current,"D-Rey Mods "+target,verify);
    }

    static ProcessStartInfo StartInfo(string folder,params string[] args)
    {
        var info=new ProcessStartInfo(Child(folder,AppExe)){UseShellExecute=false,WorkingDirectory=folder};
        foreach(var arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    // The current process stays alive until the staged app has successfully
    // loaded and confirmed the exact parent installation and version.
    internal static void StartHandoff(string stage,string target)
    {
        var id=Path.GetFileName(stage);
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\DReyMods-"+id);
        using var worker=Process.Start(StartInfo(Child(stage,AppFolder),"--apply-launcher",Environment.ProcessId.ToString(),LauncherTag,target));
        for(int i=0;i<300 && !worker.HasExited;i++)
            if(ready.WaitOne(100)) return;
        throw new IOException("Updater could not start. Your current version is unchanged.");
    }

    internal static void FinishHandoff(int pid,string current,string target)
    {
        var stage=Directory.GetParent(AppRoot);
        Require(target==LauncherTag && Rank(target)>Rank(current) && Path.GetFileName(AppRoot)==AppFolder &&
            Regex.IsMatch(stage.Name,@"\AStage-[a-f0-9]{32}\z") && stage.Parent.Name=="Data","Invalid update location.");
        Data=stage.Parent.FullName;
        string root=stage.Parent.Parent.FullName;
        Require(Child(root,@"Data\"+stage.Name+@"\"+AppFolder)==AppRoot,"Unexpected update path.");
        using var parent=Process.GetProcessById(pid);
        Require(string.Equals(parent.MainModule.FileName,Child(root,AppExe),StringComparison.OrdinalIgnoreCase),"Wrong running launcher.");
        CheckInventory(root,current);
        CheckInventory(AppRoot,target);
        using(var ready=EventWaitHandle.OpenExisting(@"Local\DReyMods-"+stage.Name)) ready.Set();
        Require(parent.WaitForExit(30000),"Launcher did not close. Update cancelled.");
        using(var gate=new Mutex(true,SingleLauncher,out bool first))
        {
            Require(first,"Another launcher is running.");
            ApplyLauncher(root,current,AppRoot,target,()=>
            {
                using var probe=Process.Start(StartInfo(root,"--verify-launcher",target));
                Require(probe.WaitForExit(30000) && probe.ExitCode==0,"Updated launcher failed startup verification.");
            });
            gate.ReleaseMutex();
        }
        Process.Start(StartInfo(root,"--after-update",Environment.ProcessId.ToString(),stage.Name));
    }

    internal static void AfterUpdate(int pid,string name)
    {
        if(!Regex.IsMatch(name,@"\AStage-[a-f0-9]{32}\z")) return;
        var stage=Child(Data,name);
        try { using var worker=Process.GetProcessById(pid); if(!worker.WaitForExit(10000)) return; }
        catch(ArgumentException) { }
        var folder=Child(stage,AppFolder);
        var files=CheckInventory(folder,LauncherTag);
        if(Hash(Child(folder,Inventory))!=Hash(Child(AppRoot,Inventory))) return;
        // Only remove files verified to be part of this exact staged release.
        foreach(var rel in files.Keys) File.Delete(Child(folder,rel));
        foreach(var sub in files.Keys.Select(Path.GetDirectoryName).Where(s=>!string.IsNullOrEmpty(s)).Distinct())
            Directory.Delete(Child(folder,sub));
        Directory.Delete(folder);Directory.Delete(stage);
    }

    internal static void VerifyLauncher(string target)
    {
        Require(LauncherTag==target,"Launcher version mismatch.");
        CheckInventory(AppRoot,target);
        var app=new System.Windows.Application();
        var view=new Launcher();
        var panel=(System.Windows.FrameworkElement)view.Content;
        panel.Measure(new System.Windows.Size(1100,720));
        panel.Arrange(new System.Windows.Rect(0,0,1100,720));
        panel.UpdateLayout();
    }
}

using System.IO.Compression;
using System.Text.Json.Nodes;

static partial class Core
{
    // Both 1.0.0 variants used external dependencies. The verified 1.0.1
    // bundle includes those same binaries and the offline manager.
    static async Task RepairGuyOriginal(Copy copy,Package original,string stage,string local,IProgress<string> progress,CancellationToken token)
    {
        var bundle = Catalog.Single(x=>x.Id==3 && x.Tag=="v1.0.1" && x.Comp==copy.Companion);
        var zip = await Fetch(bundle,local==null ? null : Path.Combine(Path.GetDirectoryName(local),bundle.Name),progress,token);
        var work = Stage(bundle,zip);
        try
        {
            ValidateStage(bundle,work);
            string Root(string path,Package p)=>Child(path,Path.GetFileNameWithoutExtension(p.Name));
            var folder = Root(work,bundle);
            var file = Child(folder,"package.json");
            var doc = JsonNode.Parse(File.ReadAllText(file));
            var rel = copy.Companion ? CompanionKey : Games[3].Key;
            var entry = doc["Payload"].AsArray().Single(x=>x["Path"].ToString().Replace('/','\\')==rel);
            Require(entry["SHA256"].ToString()==bundle.Key,"Unexpected dependency package.");
            var plugin = Child(folder,@"payload\"+rel);
            File.Copy(Child(Root(stage,original),@"payload\"+rel),plugin,true);
            Require(Hash(plugin)==original.Key,"Original plugin changed.");
            entry["SHA256"] = original.Key;
            doc["Version"] = original.Tag[1..];
            File.WriteAllText(file,doc.ToJsonString());
            token.ThrowIfCancellationRequested();
            Idle(3);
            Require(Inspect(3,copy.Root)==copy,"Installation changed.");
            await RunManager(3,folder,copy.Root,"Install");
        }
        finally { Clean(work); }
    }

    static void ManualCultic(Copy copy,Package pkg,string payload,string action)
    {
        var key = Games[2].Key;
        var previous = History(2,false).Single(p=>p.Tag==copy.Tag);
        bool remove = action=="Uninstall";
        var files = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var generated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unpack = Directory.CreateDirectory(Child(payload,"dependencies")).FullName;
        long total=0;
        foreach(var archive in new[]{"BepInEx_win_x64_5.4.23.5.zip","uuvr-mono-modern.zip"})
        {
            bool vr=archive.StartsWith("uuvr");
            using var zip=ZipFile.OpenRead(Child(payload,archive));
            foreach(var entry in zip.Entries)
            {
                if(entry.Name.Length==0)continue;
                Require((total+=entry.Length)<128*1024*1024,"Oversized dependency.");
                var rel=(vr ? @"BepInEx\" : "")+entry.FullName.Replace('/','\\');
                var src=Child(unpack,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(src));
                entry.ExtractToFile(src);
                files.Add(rel,src);
                if(!vr)continue;
                const string data="patchers/CopyToGame/Data/";
                string extra=entry.FullName.StartsWith(data) ? @"CULTIC_Data\"+entry.FullName[data.Length..].Replace('/','\\') :
                    entry.FullName.StartsWith("patchers/CopyToGame/Plugins/x64/") ? @"CULTIC_Data\Plugins\"+entry.Name : null;
                if(extra!=null){files.Add(extra,src);generated.Add(extra);}
            }
        }
        files.Add(key,Child(payload,"CulticVR.dll"));
        bool shared = false;
        foreach(var dir in new[]{@"BepInEx\plugins",@"BepInEx\patchers"})
        {
            var folder=Child(copy.Root,dir);
            if(Directory.Exists(folder) && Directory.EnumerateFiles(folder,"*.dll",new EnumerationOptions
                { RecurseSubdirectories=true, AttributesToSkip=FileAttributes.ReparsePoint, IgnoreInaccessible=false })
                .Any(f=>!files.ContainsKey(Path.GetRelativePath(copy.Root,f)))) shared=true;
        }
        var edits=new List<Edit>();
        foreach(var (rel,src) in files)
        {
            var path=Child(copy.Root,rel);
            var have=File.Exists(path) ? Hash(path) : null;
            var hash=Hash(src);
            if(rel==key) Require(have==previous.Key && hash==pkg.Key,"CULTIC plugin changed.");
            else if(remove)
            {
                if(shared || have!=hash || !(generated.Contains(rel) || rel.StartsWith(@"BepInEx\plugins\") || rel.StartsWith(@"BepInEx\patchers\")))continue;
            }
            else if(generated.Contains(rel) || have!=null) continue;
            if(!remove && have==hash)continue;
            edits.Add(new(rel,have,remove ? null : hash,remove ? null : src));
        }
        CommitFiles(copy.Root,key,edits,copy.Tag,action+" "+pkg.Tag,()=>
            Require(Inspect(2,copy.Root).Tag==(remove ? "" : pkg.Tag),"Manual CULTIC operation failed."));
    }
}

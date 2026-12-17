#if TEST
using System.IO.Compression;

static partial class Core
{
    // Run against an actual packaged build and a previous release in an
    // isolated fixture. No desktop window or installed app is touched.
    internal static void TestLauncherUpdate(string packages,string zip,string previous)
    {
        Console.WriteLine(Data);
        try
        {
            var tag=LauncherTag;
            var file=Path.GetFileName(zip);
            var size=new FileInfo(zip).Length;
            string digest=Hash(zip).ToLowerInvariant();
            var metadata=JsonSerializer.Serialize(new {
                tag_name=tag, draft=false, prerelease=false,
                assets=new[]{new{name=file,size,digest="sha256:"+digest,state="uploaded",
                    browser_download_url=$"{LauncherRepo}/releases/download/{tag}/{file}"}}
            });
            var offer=ParseOffer(metadata);
            Require(offer.Sha==digest.ToUpperInvariant(),"digest");
            Require(ParseOffer(metadata.Replace("false","true"))==null,"draft");
            Require(ParseOffer(metadata.Replace("\"prerelease\":false","\"prerelease\":true"))==null,"prerelease");
            void Reject(Action action)
            {
                try { action(); } catch(InvalidDataException) { return; }
                throw new Exception("Accepted invalid release");
            }
            Reject(()=>ParseOffer(metadata.Replace("D-Rey86","unrelated")));
            Reject(()=>ParseOffer(metadata.Replace(digest,"none")));
            Reject(()=>StageLauncher(offer with { Sha=new string('0',64) },zip));
            var before=Path.Combine(Data,"previous");
            ZipFile.ExtractToDirectory(previous,before);
            var root=Child(before,"D-Rey Mods");
            var old="v"+System.Reflection.AssemblyName.GetAssemblyName(Child(root,"DReyMods.dll")).Version.ToString(3);
            var inventory=Child(root,Inventory);
            // Only the historical fixture needs this inventory. 1.0.x has no updater.
            if(!File.Exists(inventory))
            {
                var index=Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories)
                    .ToDictionary(f=>Path.GetRelativePath(root,f),Hash);
                File.WriteAllText(inventory,JsonSerializer.Serialize(new{Tag=old,Files=index}));
            }
            var original=CheckInventory(root,old);
            foreach(var dir in new[]{"Data","Included"}) Directory.CreateDirectory(Child(root,dir));
            foreach(var name in new[]{@"Data\0.path",@"Included\mod.zip","player.txt"})
                File.WriteAllText(Child(root,name),"personal");
            string scratch=Data;
            Data=Child(root,"Data");
            var stage=StageLauncher(offer,zip);
            var next=Child(stage,AppFolder);
            Reject(()=>ApplyLauncher(root,tag,next,old,()=>{}));
            var p=Child(next,"START-HERE.txt");
            var contents=File.ReadAllBytes(p);
            File.AppendAllText(p,"tampered");
            Reject(()=>CheckInventory(next,tag));
            File.WriteAllBytes(p,contents);
            Console.WriteLine("Stable release, origin, downgrade protection and checksum tests PASS");
            bool reached=false;
            try { ApplyLauncher(root,old,next,tag,()=>{reached=true;throw new IOException("simulated startup failure");}); }
            catch(IOException ex) when(ex.Message=="simulated startup failure") {}
            Require(reached && original.All(x=>Hash(Child(root,x.Key))==x.Value),"rollback failed");
            CheckInventory(root,old);
            Console.WriteLine("Rollback on failed launcher verification PASS");
            ApplyLauncher(root,old,next,tag,()=>
            {
                using var probe=Process.Start(StartInfo(root,"--verify-launcher",tag));
                Require(probe.WaitForExit(30000) && probe.ExitCode==0,"new application probe failed");
            });
            CheckInventory(root,tag);
            foreach(var name in new[]{@"Data\0.path",@"Included\mod.zip","player.txt"})
                Require(File.ReadAllText(Child(root,name))=="personal","player file changed");
            Console.WriteLine($"Launcher {old} to {tag} and retained data PASS");
            Data=scratch;
            if(Path.GetDirectoryName(Data)==Path.GetDirectoryName(packages)&&Regex.IsMatch(Path.GetFileName(Data),"^Test-[0-9a-f]{32}$"))Directory.Delete(Data,true);
        }
        catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
    }
}
#endif

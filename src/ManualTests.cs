#if TEST
using System.IO.Compression;
static partial class Core
{
    internal static void ManualTests(string packages,string[] args)
    {
        Console.WriteLine(Data);
        try
        {
            var metro = Discover()[0].First(d=>Inspect(0,d).Ready);
            Environment.SetEnvironmentVariable("LOCALAPPDATA", Path.Combine(Data,"profile"));
            Directory.CreateDirectory(Path.GetDirectoryName(TestConfig));
            File.WriteAllText(TestConfig,"r_vsync on");
            var steamProfile=Path.Combine(Path.GetDirectoryName(TestConfig),"12345","user.cfg");
            Directory.CreateDirectory(Path.GetDirectoryName(steamProfile));
            File.WriteAllText(steamProfile,"r_vsync on");
            var managed=args.Contains("--managed");
            var catalog = Catalog.Where(p=>args.Contains(p.Id.ToString()) || p.Id==0 && args.Contains(p.Tag)).OrderBy(p=>Rank(p.Tag)).ToList();
            Require(catalog.Count>0,"Specify game ids or release tags");
            foreach (var p in catalog)
            {
                Console.WriteLine("Testing "+p.Name);
                var root=Directory.CreateDirectory(Path.Combine(Data,"Manual "+Guid.NewGuid().ToString("N"))).FullName;
                string F(string name)=>Child(root,name);
                void Write(string rel,string value="game") { var f=F(rel);Directory.CreateDirectory(Path.GetDirectoryName(f));File.WriteAllText(f,value); }
                void CopyTree(string folder,string dest)
                {
                    foreach (var file in Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories))
                    {
                        var dst=Child(dest,Path.GetRelativePath(folder,file));
                        Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.Copy(file,dst,true);
                    }
                }
                if(p.Id==0)
                {
                    foreach(var n in new[]{"metro.exe","content.vfx","goggame-1436434037.info"})
                        if(File.Exists(Path.Combine(metro,n))) File.Copy(Path.Combine(metro,n),F(n));
                    Write("vr_hand_fit_v1.txt","personal");
                }
                else Write(Games[p.Id].Exe);
                Write("UnityPlayer.dll");Write("GameAssembly.dll");Write(@"CULTIC_Data\Managed\Assembly-CSharp.dll");
                Write(@"I Know a Guy_Data\boot.config","keep=1");
                Write("save.bin","personal");
                var target=Current(p.Id,p.Comp);
                string FileOf(Package x)=>Path.Combine(packages,x.Name);
                var stage=Stage(p,FileOf(p));
                ValidateStage(p,stage);
                Copy Scan()=>Inspect(p.Id,root);
                void Run(Package item,string action)
                {
                    Execute(Scan(),item,action,FileOf(item),new Progress<string>(),default).GetAwaiter().GetResult();
                    Require(File.ReadAllText(F("save.bin"))=="personal","save");
                    if(p.Id==0)Require(File.ReadAllText(F("vr_hand_fit_v1.txt"))=="personal","calibration");
                    Console.WriteLine(action+" PASS "+Scan().Tag);
                }
                void Setup()
                {
                    if(managed) Run(p,"Install");
                    else if(p.Id==0) CopyTree(Child(stage,"Payload"),root);
                    else if(p.Id==3) CopyTree(Child(stage,Path.GetFileNameWithoutExtension(p.Name)+@"\payload"),root);
                    else if(p.Id==2)
                    {
                        ZipFile.ExtractToDirectory(Child(stage,@"payload\BepInEx_win_x64_5.4.23.5.zip"),root,true);
                        ZipFile.ExtractToDirectory(Child(stage,@"payload\uuvr-mono-modern.zip"),F("BepInEx"),true);
                        File.Copy(Child(stage,@"payload\CulticVR.dll"),F(Games[2].Key),true);
                    }
                    else CopyTree(stage,root);
                    var c=Scan();
                    Require(c.Maintain && c.Tag==p.Tag && c.Companion==p.Comp && c.Update==(target.Tag!=p.Tag),"wrong scan "+c);
                }
                Setup();
                if (!managed && p.Id==0 && p.Tag=="v0.1.0-beta.3")
                {
                    RenderMetro(Scan(),packages);
                    var core=F("d3d11.dll");
                    var plugin=F("openvr_api.dll");
                    var expected=Hash(plugin);
                    var bytes=File.ReadAllBytes(plugin);
                    File.AppendAllText(plugin,"other mod");
                    try { Run(p,"Uninstall"); throw new Exception("accepted altered file"); }
                    catch(InvalidDataException ex) when(ex.Message.Contains("conflicting file")) {}
                    File.WriteAllBytes(plugin,bytes);
                    using(var locked=File.Open(core,FileMode.Open,FileAccess.Read,FileShare.Read))
                    {
                        try { Run(p,"Uninstall"); throw new Exception("removed locked file"); }
                        catch(IOException) {}
                    }
                    Require(Scan().Tag==p.Tag && Hash(plugin)==expected &&
                        MetroVersions.Value[p.Tag].Files.All(x=>Hash(F(x.Key))==x.Value),"manual rollback");
                    Console.WriteLine("Manual conflict and locked-file rollback PASS");
                }
                if(!managed && p.Id!=0)
                {
                    Run(p.Id==3 && p.Tag=="v1.0.0" ? target : p,"Uninstall");
                    Setup();
                }
                if(p.Id==0 && File.Exists(F(@"MetroOFXR\ofxr_bridge.ini"))) File.AppendAllText(F(@"MetroOFXR\ofxr_bridge.ini"),";custom");
                var repair=p.Id switch {0=>"openvr_api.dll",1=>@"BepInEx\plugins\SupermarketSimulatorVR\openxr_loader.dll",2=>@"BepInEx\plugins\Uuvr.dll",3=>"winhttp.dll",_=>@"PC2VR\openxr_loader.dll"};
                if(File.Exists(F(repair)))File.Delete(F(repair));
                Run(p,"Reinstall");
                Require(File.Exists(F(repair)),"dependency repair "+repair);
                if(!managed)
                {
                    Run(p,"Uninstall");
                    if(p.Id==2)Require(!File.Exists(F(@"BepInEx\plugins\Uuvr.dll")),"UUVR still enabled");
                }
                if(target.Tag!=p.Tag)
                {
                    if(!managed)Setup();
                    Fetch(p,FileOf(p),null,default).GetAwaiter().GetResult();
                    Run(target,"Update");
                    Run(target,"Uninstall");
                }
                Clean(stage);
            }
            Console.WriteLine("PASS "+catalog.Count+" packages");
            if(Path.GetDirectoryName(Data)==Path.GetDirectoryName(packages)&&Regex.IsMatch(Path.GetFileName(Data),"^Test-[0-9a-f]{32}$"))Directory.Delete(Data,true);
        }
        catch(Exception ex) { Console.WriteLine(ex); Environment.ExitCode=1; }
    }
}
#endif

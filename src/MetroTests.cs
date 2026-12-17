#if TEST
using System.Windows;
using System.Windows.Media.Imaging;
static partial class Core
{
    internal static string TestConfig => Path.Combine(Data, @"profile\4A Games\Metro 2033\user.cfg");
    internal static void MetroTests(string packages)
    {
        Console.WriteLine(Data);
        try
        {
            var dirs = Discover()[0];
            Environment.SetEnvironmentVariable("LOCALAPPDATA", Path.Combine(Data,"profile"));
            Directory.CreateDirectory(Path.GetDirectoryName(TestConfig));
            var old = Catalog.Single(p => p.Id == 0 && p.Tag == "v0.1.0-beta.8");
            var current = Current(0);
            var variants = new HashSet<string>();
            foreach (var src in dirs.Where(d => Inspect(0,d).Ready))
            {
                var root = Directory.CreateDirectory(Path.Combine(Data,"Metro "+variants.Count)).FullName;
                string F(string name) => Child(root,name);
                foreach (var name in new[]{"metro.exe","content.vfx"}) File.Copy(Path.Combine(src,name),F(name));
                const string marker = "goggame-1436434037.info";
                if (File.Exists(Path.Combine(src,marker))) File.Copy(Path.Combine(src,marker),F(marker));
                variants.Add(Hash(F("metro.exe")));
                File.WriteAllText(TestConfig,"r_vsync on");
                File.WriteAllText(F("d3dx.ini"),"original");
                var calibration = F("vr_hand_fit_v1.txt");
                File.WriteAllText(calibration,"calibration");
                Copy Scan() => Inspect(0,root);
                void Run(Package p,string action)
                {
                    Execute(Scan(),p,action,action=="Uninstall"?null:Path.Combine(packages,p.Name),new Progress<string>(),default).GetAwaiter().GetResult();
                    Require(File.ReadAllText(calibration)=="calibration","calibration lost");
                    Console.WriteLine(action+" PASS "+Scan().Status);
                }
                Run(old,"Install");
                Require(Scan().Maintain && Scan().Update && PlayTarget(Scan())==F(Games[0].Key),"Metro actions");
                var ini=F(@"MetroOFXR\ofxr_bridge.ini");
                File.AppendAllText(ini,";custom");
                var prefs=Hash(ini);
                var config=Hash(TestConfig);
                if (variants.Count==1)
                {
                    RenderMetro(Scan(),packages);
                    var receipt=F("Metro2033ReduxVR.install.json");
                    var original=File.ReadAllBytes(receipt);
                    File.WriteAllText(receipt,File.ReadAllText(receipt).Replace(old.Tag,"PR2-Candidate"));
                    Require(!Scan().Maintain && Scan().Playable,"local guard");
                    File.WriteAllBytes(receipt,original);
                    var mod=F("d3dx.ini");
                    var bytes=File.ReadAllBytes(mod);
                    File.AppendAllText(mod,";foreign");
                    try { Run(old,"Uninstall"); throw new Exception("edited file removed"); }
                    catch(IOException e) when(e.Message.Contains("Local changes")) {}
                    File.WriteAllBytes(mod,bytes);
                    var before=Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories).ToDictionary(x=>x,Hash);
                    var stage=Stage(current,Path.Combine(packages,current.Name));
                    try
                    {
                        File.WriteAllText(Child(stage,"Install-Metro2033ReduxVR.ps1"),"""
                            param($GamePath,$UserConfigPath,[switch]$NonInteractive)
                            [IO.File]::WriteAllText("$GamePath\d3dx.ini","partial")
                            [IO.File]::WriteAllText($UserConfigPath,"partial")
                            [IO.File]::WriteAllText("$GamePath\reached","yes")
                            exit 1
                            """);
                        try { MetroMaintenance(Scan(),current,"Update",stage,default).GetAwaiter().GetResult(); throw new Exception("failure ignored"); }
                        catch(IOException e) when(e.Message.Contains("previous installation was restored")) {}
                        Require(File.Exists(F("reached")) && before.All(x=>Hash(x.Key)==x.Value) && Hash(TestConfig)==config,"rollback");
                        Console.WriteLine("Local build, edited payload and post-uninstall rollback PASS");
                    }
                    finally { Clean(stage); }
                }
                Run(current,"Update");
                Require(Hash(ini)==prefs && Hash(TestConfig)==config && !Scan().Update,"upgrade settings");
                File.Delete(F("d3d11.dll"));
                Run(current,"Reinstall");
                Require(File.Exists(F("d3d11.dll")) && Hash(ini)==prefs && Hash(TestConfig)==config,"repair");
                File.Delete(Cache(current));
                Run(current,"Uninstall");
                Require(File.ReadAllText(F("d3dx.ini"))=="original" && !File.Exists(F(Games[0].Key)),"original files");
            }
            Require(variants.Count==2,"need Steam and GOG Legacy fixtures");
            Console.WriteLine("Metro Steam and GOG PASS");
            if(Path.GetDirectoryName(Data)==Path.GetDirectoryName(packages)&&Regex.IsMatch(Path.GetFileName(Data),"^Test-[0-9a-f]{32}$"))Directory.Delete(Data,true);
        }
        catch(Exception ex) { Console.WriteLine(ex); Environment.ExitCode=1; }
    }
    static void RenderMetro(Copy copy,string packages)
    {
        var launcher=new Launcher {artwork=SteamArt.Load()};
        launcher.copies[0]=copy;
        launcher.PreviewGame(0);
        var panel=(FrameworkElement)launcher.Content;
        var size=new Size(1360,864);
        panel.Measure(size); panel.Arrange(new Rect(size)); panel.UpdateLayout();
        var bmp=new RenderTargetBitmap(1360,864,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(panel);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var output=File.Create(Path.Combine(Path.GetDirectoryName(packages),"Metro-Direct.png"));
        encoder.Save(output);
    }
}
#endif

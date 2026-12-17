#if TEST
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Core
{
    internal static void BundleTests(string packages,string[] args)
    {
        Console.WriteLine(Data);
        try
        {
            var folders = Discover();
            Environment.SetEnvironmentVariable("LOCALAPPDATA",Path.Combine(Data,"profile"));
            Directory.CreateDirectory(Path.GetDirectoryName(TestConfig));
            File.WriteAllText(TestConfig,"r_vsync on");
            var list = Catalog.Where(p=>p.Current && args.Contains(p.Id.ToString())).ToList();
            Require(list.Count>0,"Supply game IDs");
            foreach(var pkg in list)
            {
                string mod = Path.GetFileNameWithoutExtension(pkg.Name);
                var archive=Path.Combine(packages,mod+"-with-D-Rey-Mods-"+LauncherTag+".zip");
                Console.WriteLine("Bundle "+mod);
                var sandbox=Directory.CreateDirectory(Path.Combine(Data,"Case-"+pkg.Id+pkg.Comp)).FullName;
                ZipFile.ExtractToDirectory(archive,sandbox);
                var app=Child(sandbox,"D-Rey Mods");
                var item=ReadBundle(app);
                Require(item.Package==pkg && Hash(item.File)==pkg.Sha,"Incorrect inner package");
                Require(!Directory.Exists(Child(app,"Data")),"Dirty distribution");
                var root=Directory.CreateDirectory(Child(sandbox,"Game")).FullName;
                var id=pkg.Id;
                var actual=folders[id].FirstOrDefault(d=>Inspect(id,d).Ready) ?? folders[id].FirstOrDefault();
                if(id==2 && args.Length>2 && Directory.Exists(args[2])) actual=Path.GetFullPath(args[2]);
                void CopyBase(string rel)
                {
                    var dst=Child(root,rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    if(actual!=null) File.Copy(Path.Combine(actual,rel),dst);
                    else { Require(id==2,"Missing game"); File.WriteAllText(dst,"CULTIC fixture"); }
                }
                Console.WriteLine(actual==null?"Fixture game files":"Copied base files");
                CopyBase(Games[id].Exe);
                if(id==0)
                {
                    CopyBase("content.vfx");
                    if(File.Exists(Path.Combine(actual,"goggame-1436434037.info")))CopyBase("goggame-1436434037.info");
                }
                if(id==2) {CopyBase("UnityPlayer.dll");CopyBase(@"CULTIC_Data\Managed\Assembly-CSharp.dll");}
                if(id==3) {CopyBase("UnityPlayer.dll");CopyBase("GameAssembly.dll");CopyBase(@"I Know a Guy_Data\boot.config");}
                var gameHash=Hash(Child(root,Games[id].Exe));
                var c=Inspect(id,root);
                Require(BundleAction(c,pkg)=="Install","Missing included install");
                var ui=new Launcher(app);
                ui.copies[id]=c;
                ui.Draw();
                var panel=(FrameworkElement)ui.Content;
                var size=new Size(1360,864);
                panel.Measure(size);panel.Arrange(new Rect(size));panel.UpdateLayout();
                IEnumerable<DependencyObject> Walk(DependencyObject o)
                {
                    yield return o;
                    for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++)
                        foreach(var x in Walk(VisualTreeHelper.GetChild(o,i)))yield return x;
                }
                string label="Install included "+(id!=3?"mod":pkg.Comp?"Companion":"VR");
                Require(Walk(panel).OfType<Button>().Any(b=>b.IsEnabled && b.Content is TextBlock t && t.Text==label),"Missing "+label);
                var bitmap=new RenderTargetBitmap(1360,864,96,96,PixelFormats.Pbgra32);
                bitmap.Render(panel);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var png=File.Create(Path.Combine(Path.GetDirectoryName(packages),"Bundle-"+id+pkg.Comp+".png")))encoder.Save(png);
                void Run(string action)
                {
                    Execute(Inspect(id,root),pkg,action,action=="Install"?item.File:null,new Progress<string>(),default).GetAwaiter().GetResult();
                    Require(Hash(Child(root,Games[id].Exe))==gameHash && !File.Exists(Child(root,"DReyMods.exe")),"Game folder changed unexpectedly");
                }
                Require(!File.Exists(Cache(pkg)),"Unexpected cache");
                Run("Install");
                Require(BundleAction(Inspect(id,root),pkg)=="Reinstall","Reinstall not enabled");
                Run("Reinstall");Run("Uninstall");
                Require(Inspect(id,root).Tag=="","Removal failed");
                File.AppendAllText(item.File,"x");
                try {ReadBundle(app);throw new Exception("Accepted corrupted package");}
                catch(InvalidDataException) {}
                Console.WriteLine("Included install, repair, uninstall, UI and invalid size PASS");
            }
            if(Path.GetDirectoryName(Data)==Path.GetDirectoryName(packages)&&Regex.IsMatch(Path.GetFileName(Data),"^Test-[0-9a-f]{32}$"))Directory.Delete(Data,true);
        }
        catch(Exception ex){Console.WriteLine(ex); Environment.ExitCode=1;}
    }
}
#endif

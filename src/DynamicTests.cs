#if TEST
using System.Windows;
using System.Windows.Media.Imaging;
static partial class Core
{
    internal static void TestFeed(string packages)
    {
        // Recreate synthetic ZIPs in the isolated test directory if no external
        // register_game.py fixture was supplied.
        if(!File.Exists(Path.Combine(packages,"games.json")))
        {
            packages=Data;
            const string repo="ExampleVR",key="BepInEx/plugins/ExampleVR/ExampleVR.dll";
            var editions=new List<Edition>();
            foreach(var tag in new[]{"v1.0.0","v1.1.0"})
            {
                var file=Path.Combine(Data,repo+"-"+tag+".zip");
                var content=System.Text.Encoding.UTF8.GetBytes(tag);
                using(var zip=System.IO.Compression.ZipFile.Open(file,System.IO.Compression.ZipArchiveMode.Create))
                    foreach(var name in new[]{"README.md","payload/"+key,"payload/ExampleVR/test.dat"})
                        using(var stream=zip.CreateEntry(name).Open()) stream.Write(content);
                editions.Add(new(tag,Hash(file),Convert.ToHexString(SHA256.HashData(content)),new FileInfo(file).Length));
            }
            var entry=new Listing(repo,"Example VR",2000000123,"ExampleFixture.exe",key,"Steam / OpenXR","Test catalog entry.",editions.ToArray());
            File.WriteAllBytes(Path.Combine(Data,"games.json"),JsonSerializer.SerializeToUtf8Bytes(new GameFeed(1,[entry])));
            var name2="ExampleVR-v1.2.0.zip";
            File.WriteAllText(Path.Combine(Data,"next.json"),JsonSerializer.Serialize(new[]{new {
                tag_name="v1.2.0",draft=false,prerelease=false,assets=new[]{new { name=name2,size=42,state="uploaded",
                digest="sha256:"+new string('a',64),browser_download_url="https://github.com/D-Rey86/ExampleVR/releases/download/v1.2.0/"+name2 }}}}));
        }
        var path=Path.Combine(packages,"games.json");
        var bytes=File.ReadAllBytes(path);
        var feed=JsonSerializer.Deserialize<GameFeed>(bytes);
        var g=feed.Games.Single();
        var root=Directory.CreateDirectory(Path.Combine(Data,"Steam","steamapps","common","Fake")).FullName;
        var apps=Directory.GetParent(root).Parent.FullName;
        var steam=Directory.GetParent(apps).FullName;
        Require(MergeFeed(bytes,true) && Games.Length==6 && Current(5).Tag=="v1.1.0","feed install");
        Require(!MergeFeed(bytes,false),"idempotent feed");
        foreach(var bad in new[]{g with{Repo="Bad/Path"},g with{Key="../bad.dll"},g with{Steam=Games[0].Steam},g with{Exe="../bad.exe"},g with{Releases=[]}})
        {
            try { MergeFeed(JsonSerializer.SerializeToUtf8Bytes(new GameFeed(1,[bad])),true); throw new Exception("invalid game"); }
            catch(InvalidDataException){}
        }
        LoadSavedFeed();
        Require(Games.Length==6 && Games[5].Repo==g.Repo,"cache preservation");
        File.WriteAllText(Path.Combine(apps,"appmanifest_"+g.Steam+".acf"),"\"installdir\" \"Fake\"");
        Require(Discover(steam,false)[5].Count==0,"missing game");
        File.WriteAllText(Path.Combine(root,g.Exe),"base game");
        var absent=Enumerable.Range('D',23).Select(c=>((char)c)+@":\").First(d=>!Directory.Exists(d));
        var hint=Directory.CreateDirectory(Path.Combine(Data,"SteamHint","steamapps")).FullName;
        File.WriteAllText(Path.Combine(hint,"libraryfolders.vdf"),"\"path\" \""+absent+"\"\n\"path\" \""+steam+"\"");
        Require(Discover(Path.GetDirectoryName(hint),false)[5].Single()==root,"skip missing drive");
        var p=Current(5);var old=History(5,false).Single(x=>x.Tag=="v1.0.0");
        string Zip(Package x)=>Path.Combine(packages,x.Name);
        var installedKey=Child(root,Games[5].Key);
        void Run(Package x,string action) => Execute(Inspect(5,root),x,action,Zip(x),new Progress<string>(),default).GetAwaiter().GetResult();
        var foreign=Child(root,"unrelated.txt");
        File.WriteAllText(foreign,"player");
        Run(old,"Install");
        Require(Inspect(5,root).Update && PlayTarget(Inspect(5,root))=="steam://rungameid/"+g.Steam,"update and play");
        Require(!File.Exists(Path.Combine(root,"README.md")),"docs leaked");
        File.Delete(Child(root,Receipt));
        Require(!Inspect(5,root).Managed && Inspect(5,root).Known,"manual detection");
        Run(p,"Update");
        File.Delete(installedKey);
        Require(Inspect(5,root).Repair,"missing plugin");
        Run(p,"Reinstall");
        var launcher=new Launcher();
        launcher.copies[5]=Inspect(5,root);
        launcher.PreviewGame(5);
        var panel=(FrameworkElement)launcher.Content;var dim=new Size(1360,864);
        panel.Measure(dim);panel.Arrange(new Rect(dim));panel.UpdateLayout();
        var bmp=new RenderTargetBitmap(1360,864,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(panel);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create(Path.Combine(packages,"preview.png")))enc.Save(file);
        Run(p,"Uninstall");
        Require(!File.Exists(installedKey) && File.ReadAllText(Child(root,g.Exe))=="base game","removal");
        Require(File.ReadAllText(foreign)=="player","foreign data changed");
        var json=File.ReadAllText(Path.Combine(packages,"next.json"));
        Require(Select(5,json)=="v1.2.0","future GitHub version");
        Console.WriteLine("Dynamic catalog, stale Steam path, manual detection, lifecycle, render, play and future release PASS");
    }
}
#endif

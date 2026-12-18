#if TEST
using System.Windows;
using System.Windows.Media.Imaging;
class Tests {
 [STAThread] static void Main(string[] args){
 var packages=Path.GetFullPath(args[0]);Data=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(packages),"Test-"+Guid.NewGuid().ToString("N"))).FullName;
 var app=new Application();
 if(args.Contains("--feed")){
 try {TestFeed(packages);} finally {Directory.Delete(Data,true);}
 return;
 }
 if(args.Length==4 && args[1]=="--launcher"){TestLauncherUpdate(packages,args[2],args[3]);return;}
 if(args.Contains("--bundles")){ BundleTests(packages,args); return; }
 if(args.Contains("--manual")){ ManualTests(packages,args); return; }
 if(args.Contains("--metro")){ MetroTests(packages); return; }
  foreach(var yes in new[]{"bHaptics: yes","Features\r\n- Added bHaptics vest support.\r\n","Adds bHaptics support"})
 Require(AnnouncesVest(yes),"missed "+yes);
 foreach(var no in new[]{"bHaptics: no","No bHaptics support","Added bHaptics support later","bHaptics vest planned","controller haptics"})
 Require(!AnnouncesVest(no),"false positive "+no);
 Require(Launcher.NeedsVestUpdate(new Copy(0,"","v0.1.0-test.4",false,false,"",""),VestTags[0]) &&
 Launcher.NeedsVestUpdate(new Copy(2,"","v1.0.0",false,false,"",""),VestTags[2]),"vest cutoffs");
 var testImages=Directory.CreateDirectory(Path.Combine(Data,"art",Games[0].Steam.ToString())).FullName;
 File.WriteAllText(Path.Combine(testImages,"library_hero.jpg"),new string('x',200));
 Require(SteamArt.Load(Path.Combine(Data,"art")).Count==0,"corrupt fallback");
 var dirs=Discover();
 var launcher=new Launcher(); launcher.artwork=SteamArt.Load(); Console.WriteLine($"Steam artwork • {launcher.artwork.Count}/10"); Require(SteamArt.Load(Data).Count==0,"fallback");
 for(int i=0;i<5;i++){
 string snapshot=File.ReadAllText(Path.Combine(packages,Games[i].Repo+".json"));
  Require(Select(i,snapshot)==Current(i).Tag,"selection");
 var next=snapshot.Replace(Current(i).Tag[1..],"92.1.0");
 var installed=new Copy(i,Data,Current(i).Tag,false,true,"","");
 if(i==1){
 var entries=System.Text.Json.Nodes.JsonNode.Parse(next).AsArray();
 var upcoming=entries.First(e=>e["tag_name"].ToString()=="v92.1.0");
 upcoming["body"]="bHaptics: yes";
 void LoadFixture(){File.WriteAllText(Path.Combine(Data,"1.json"),entries.ToJsonString());Check(1,false,false).GetAwaiter().GetResult();}
 LoadFixture();Require(VestTags[1]=="v92.1.0","new vest release");
 var later=System.Text.Json.Nodes.JsonNode.Parse(upcoming.ToJsonString().Replace("92.1.0","93.1.0"));
 later["body"]="Fixes";entries.Insert(0,later);LoadFixture();
 Require(VestTags[1]=="v92.1.0" && Latest[1]=="v93.1.0","preserve vest through update");
 upcoming["draft"]=true;LoadFixture();Require(VestTags[1]==null,"draft vest");
 }
 Latest[i]=Select(i,next);
 Require(installed.Status=="Update Available"&&Latest[i]=="v92.1.0","update detection");
 Latest[i]=Current(i).Tag;
 Require(!installed.Update,"equal release");
 Console.WriteLine($"Update detection PASS • {i}");
 if(i==3)Require(Select(i,snapshot,true)==Current(i,true).Tag,"variant");
 File.WriteAllText(Path.Combine(Data,i+".json"),snapshot);Console.WriteLine(Check(i,false,args.Contains("--live")).GetAwaiter().GetResult());
 if(dirs[i].Count>0){var c=Inspect(i,dirs[i][0]);Console.WriteLine(c);launcher.copies[i]=c;}
 }
  if(dirs[0].Count>1){
 var original=launcher.copies[0];
 var second=Inspect(0,dirs[0][1]);
 Require(second.Root!=original.Root&&second.Id==original.Id,"mixed storefronts");
 Console.WriteLine($"Metro copies • {dirs[0].Count} • other launcher verified {second.VerifiedMetro}");
 }
 launcher.Draw();
 for(int screen=0;screen<5;screen++){ launcher.PreviewGame(screen); var panel=(FrameworkElement)launcher.Content;var dim=new Size(1360,864);
 panel.Measure(dim);panel.Arrange(new Rect(dim));panel.UpdateLayout();
 var labels=Walk(panel).OfType<System.Windows.Controls.TextBlock>().Select(t=>t.Text).ToList();
 Require(labels.Count(t=>t.StartsWith("bHaptics Vest") && !t.Contains("("))==2,"two vest badges");
 Require(labels.Any(t=>t.Contains("bHaptics Player") || t.Contains("for bHaptics Vest support."))==(screen is 0 or 2),"vest details "+screen);
 var buttons=Walk(panel).OfType<System.Windows.Controls.Button>().Where(b=>b.Content is System.Windows.Controls.TextBlock).ToArray();
 foreach(string action in new[]{"Play","Install","Reinstall","Uninstall","Update"})
 Require(buttons.Any(b=>((System.Windows.Controls.TextBlock)b.Content).Text.StartsWith(action)&&(action!="Update"||((System.Windows.Controls.TextBlock)b.Content).Text.Trim()=="Update"||((System.Windows.Controls.TextBlock)b.Content).Text.StartsWith("Update to"))),"missing "+action);
 if(screen!=0&&launcher.copies[screen].Known&&launcher.copies[screen].Ready){
 foreach(string action in new[]{"Play","Reinstall","Uninstall"})Require(buttons.Any(b=>b.IsEnabled&&((System.Windows.Controls.TextBlock)b.Content).Text==action),"hidden "+action);
 }
 var bmp=new RenderTargetBitmap(1360,864,96,96,System.Windows.Media.PixelFormats.Pbgra32);
 bmp.Render(panel);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
 using(var o=File.Create(Path.Combine(Path.GetDirectoryName(packages),"Steam-"+screen+".png")))encoder.Save(o); } var size=new Size(1360,864);
  IEnumerable<System.Windows.DependencyObject> Walk(System.Windows.DependencyObject parent){
 yield return parent;
 for(int k=0;k<System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);k++)
 foreach(var item in Walk(System.Windows.Media.VisualTreeHelper.GetChild(parent,k)))yield return item;
 }
 launcher.launcherUpdate=new Offer("v99.0.0","fixture.zip",12,"");
 foreach(var nav in new[]{"Updates","Settings","Activity","Library"}){
 var current=(FrameworkElement)launcher.Content;
 current.Measure(size);current.Arrange(new Rect(size));current.UpdateLayout();
 var b=Walk(current).OfType<System.Windows.Controls.Button>().Single(b=>b.Content is System.Windows.Controls.TextBlock t&&t.Text.Trim().StartsWith(nav));
 b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
 Require(current!=launcher.Content,"nav "+nav);
 var page=(FrameworkElement)launcher.Content;
 foreach(var dim in new[]{new Size(920,560),size}){
    page.Measure(dim);page.Arrange(new Rect(dim));page.UpdateLayout();
    if(nav=="Updates"){
        Require(Walk(page).OfType<System.Windows.Controls.TextBlock>().Any(t=>t.Text=="Update and restart"),"launcher action");
        Require(Walk(page).OfType<System.Windows.Controls.TextBlock>().Any(t=>t.Text.Contains("v99.0.0")),"launcher banner");
    }
    foreach(var (label,url) in new[]{("Report Issues","https://tinyurl.com/D-Rey-VR-Mods-Issues"),("Support My Work","https://ko-fi.com/drey813107"),("Patreon","https://www.patreon.com/D_Rey")}){
        var link=Walk(page).OfType<System.Windows.Controls.Button>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)==label);
        var point=link.TranslatePoint(new Point(),page);
        Require(link.IsEnabled && link.ActualWidth>(label=="Patreon" ? 60 : 80) && link.ActualWidth>=((FrameworkElement)link.Content).DesiredSize.Width && point.X>=0 && point.X+link.ActualWidth<=dim.Width && point.Y+link.ActualHeight<=dim.Height,"link layout "+label);
        string opened=null;
        launcher.OpenLink=value=>opened=value;
        link.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(opened==url && launcher.Content==page,"link destination "+label);
    }
 }
 Console.WriteLine("Footer links PASS "+nav);
 }
 Console.WriteLine("Navigation PASS");
 for(int game=1;game<=4;game++){
    var tempRoot=Directory.CreateDirectory(Path.Combine(Data,"ui-"+game)).FullName;
    File.WriteAllText(Child(tempRoot,Games[game].Exe),"patched game");
    var tempKey=Child(tempRoot,Games[game].Key);
    Directory.CreateDirectory(Path.GetDirectoryName(tempKey));
    var release=Current(game);
    using(var archive=System.IO.Compression.ZipFile.OpenRead(Path.Combine(packages,release.Name))){
       var entry=archive.Entries.Single(e=>Path.GetFileName(e.FullName)==Path.GetFileName(tempKey));
       using var input=entry.Open();using var output=File.Create(tempKey);input.CopyTo(output);
    }
    var saved=Steam[game];Steam[game]=tempRoot;
    launcher.copies[game]=Inspect(game,tempRoot);
    var latest=Latest[game];Latest[game]="v92.1.0";
    launcher.PreviewGame(game);
    var ui=(FrameworkElement)launcher.Content;ui.Measure(size);ui.Arrange(new Rect(size));ui.UpdateLayout();
    string target=null;launcher.StartSteam=uri=>target=uri;
    var active=Walk(ui).OfType<System.Windows.Controls.Button>().Where(b=>b.IsEnabled&&b.Content is System.Windows.Controls.TextBlock).ToArray();
    Require(active.Any(b=>((System.Windows.Controls.TextBlock)b.Content).Text.StartsWith("Update to v92.1.0")),"disabled update");
    active.Single(b=>((System.Windows.Controls.TextBlock)b.Content).Text=="Play").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    Require(target=="steam://rungameid/"+Games[game].Steam,"wrong Steam request");
    Steam[game]=saved;Latest[game]=latest;
    Console.WriteLine("Play request and update control PASS "+Games[game].Name);
 }
 Require(Rank("v0.1.0-beta.10")>Rank("v0.1.0-beta.9")&&Rank("v0.1.0")>Rank("v0.1.0-beta.10"),"rank");
 var apps=Directory.CreateDirectory(Path.Combine(Data,"steamapps")).FullName;
 Require(Discover(Data,false).All(l=>l.Count==0),"empty");
 var path=Directory.CreateDirectory(Path.Combine(apps,"common","Metro")).FullName;File.WriteAllText(Path.Combine(path,"metro.exe"),"dummy");
 File.WriteAllText(Path.Combine(apps,"appmanifest_286690.acf"),"\"installdir\" \"Metro\"");
 File.WriteAllText(Path.Combine(apps,"libraryfolders.vdf"),"\"path\" \"Z:\\missing\"\n\"path\" \""+Data+"\"");
 var other=Directory.CreateDirectory(Path.Combine(Data,"other","steamapps")).FullName;
 File.Copy(Path.Combine(apps,"libraryfolders.vdf"),Path.Combine(other,"libraryfolders.vdf"));
 Require(Discover(Path.GetDirectoryName(other),false)[0].Single()==path,"stale");
 Require(Inspect(0,path).Block!="","Metro Legacy check");
 foreach(var p in Catalog.Where(p=>p.Current).OrderByDescending(p=>p.Id is 2 or 3)){
 string file=Path.Combine(packages,p.Name);
  if(args.Contains("--live")&&(p.Id==2||p.Id==4)){
 var remote=FromGitHub(p.Id,p.Comp,p.Tag).GetAwaiter().GetResult();
 Require(remote.Sha==p.Sha&&remote.Name==p.Name,"release API");
 Require(Hash(Fetch(remote,null,null,default).GetAwaiter().GetResult())==p.Sha,"live download");
 Console.WriteLine("GitHub download PASS "+p.Name);
 }
 Require(Hash(file)==p.Sha,"digest");Require(Fetch(p,file,null,default).GetAwaiter().GetResult()==Cache(p),"offline import");
 var stage=Stage(p,file);
 try{
  Console.WriteLine(p.Name);
 Require(ValidateStage(p with {Key=""},stage).Key==p.Key,"dynamic package validation");
 if(p.Id is 2 or 3){
    var fake=Directory.CreateDirectory(Path.Combine(Data,"sim"+p.Id+p.Comp)).FullName;
    string Touch(string rel,string text="arbitrary updated game bytes"){
        var f=Child(fake,rel);Directory.CreateDirectory(Path.GetDirectoryName(f));File.WriteAllText(f,text);return f;
    }
    Touch(Games[p.Id].Exe);Touch("UnityPlayer.dll");
    var boot=Touch(@"I Know a Guy_Data\boot.config","keep=1");
    Touch("GameAssembly.dll");Touch(@"CULTIC_Data\Managed\Assembly-CSharp.dll");
    var save=Touch("save.bin","preserve");
    void Do(string action,Package item){
        var c=Inspect(p.Id,fake);
        Require(c.Block==""&&PlayTarget(c)=="steam://rungameid/"+Games[p.Id].Steam,"play after patch");
        Execute(c,item,action,Path.Combine(packages,item.Name),new Progress<string>(),default).GetAwaiter().GetResult();
        Require(File.ReadAllText(save)=="preserve","save lost");Console.WriteLine(item.Name+" "+action+" PASS");
    }
    if(p.Id==2){
        var old=Catalog.Single(x=>x.Id==2&&!x.Current);
        Do("Install",old);Do("Update",p);
        File.Delete(Child(fake,"winhttp.dll"));
    }else Do("Install",p);
    Do("Reinstall",p);
    Require(File.Exists(Child(fake,"winhttp.dll")),"repair");
    Do("Uninstall",p);
    Require(File.ReadAllText(boot).Trim()=="keep=1","boot cleanup");
 }
 if(p.Id==4){
 var previous=Catalog.Single(x=>x.Id==4&&x.Tag=="v0.1.0-alpha.2");
 var oldFile=Fetch(previous,Path.Combine(packages,previous.Name),null,default).GetAwaiter().GetResult();
 var oldFolder=Stage(previous,oldFile);
 var pc=Directory.CreateDirectory(Path.Combine(Data,"upgrade")).FullName;
 try{
 Apply(previous,oldFolder,pc,"Install");File.Delete(Child(pc,Receipt));Require(File.Exists(Child(pc,@"PC2VR\VRMenu.js")),"old VRMenu missing");
 var settings=Child(pc,@"PC2VR\pc2vr.ini");File.WriteAllText(settings,"custom controls");
 var dll=Child(pc,"version.dll");
 File.WriteAllText(dll,"other mod");
 try{Upgrade(previous,p,stage,pc);throw new Exception("failed to protect foreign DLL");}catch(InvalidDataException){}
 Require(File.ReadAllText(dll)=="other mod","foreign DLL lost");
 File.Copy(Child(oldFolder,"version.dll"),dll,true);
 Upgrade(previous,p,stage,pc);
 Require(Hash(dll)==p.Key&&File.ReadAllText(settings)=="custom controls"&&!File.Exists(Child(pc,@"PC2VR\VRMenu.js")),"update");
 Apply(p,stage,pc,"Uninstall");
 Require(!File.Exists(dll)&&File.ReadAllText(settings)=="custom controls","uninstall after update");
 Console.WriteLine("Planet Coaster 2 Alpha 2 to Beta 1 PASS");
 }finally{Clean(oldFolder);}
 }
 if(p.Id is 1 or 4){
 var root=Directory.CreateDirectory(Path.Combine(Data,"game"+p.Id)).FullName;
 var key=Child(root,Games[p.Id].Key);
  File.WriteAllText(Child(root,Games[p.Id].Exe),"test fixture");
 if(p.Id==1){Directory.CreateDirectory(Child(root,"Supermarket Simulator_Data"));File.WriteAllText(Child(root,@"Supermarket Simulator_Data\globalgamemanagers"),"v9.9.9(999)\0");}
 var sentinel=Child(root,"saves.txt");File.WriteAllText(sentinel,"keep");
 Apply(p,stage,root,"Install");Require(Hash(key)==p.Key,"install");
 File.Delete(Child(root,Receipt));
 var existing=Inspect(p.Id,root);
 Require(existing.Maintain&&existing.Playable&&!existing.Managed,"manual actions");
 Execute(existing,p,"Reinstall",file,new Progress<string>(),default).GetAwaiter().GetResult();
 Require(Inspect(p.Id,root).Managed,"adopt");
 Console.WriteLine("Manual install repair PASS "+p.Name);
 var ini=p.Id==4?Child(root,@"PC2VR\pc2vr.ini"):Child(root,@"BepInEx\plugins\other.dll");File.WriteAllText(ini,"personal");
 Require(Inspect(p.Id,root).Managed,"owned");File.Delete(key);Require(Inspect(p.Id,root).Repair,"repair state");Apply(p,stage,root,"Reinstall");Require(Hash(key)==p.Key,"repair");
  var uninstall=p;
 if(p.Id==1){
    var candidate=p with {Tag="v0.1.1",Name="SupermarketSimulatorVR-0.1.1.zip",Key="",Current=false};
    string testZip=Path.Combine(Data,"candidate.zip");
    File.Copy(file,testZip);
    using(var archive=System.IO.Compression.ZipFile.Open(testZip,System.IO.Compression.ZipArchiveMode.Update)){
        foreach(var name in new[]{"CHANGELOG.md","BepInEx/plugins/SupermarketSimulatorVR/openxr_loader.dll","BepInEx/plugins/SupermarketSimulatorVR/SupermarketSimulatorVR.dll"}){
            using var stream=archive.GetEntry(name).Open();stream.Position=stream.Length;stream.WriteByte(7);
        }
    }
    candidate=candidate with{Sha=Hash(testZip),Size=new FileInfo(testZip).Length};
    var original=Inspect(1,root);
    Require(original.Block==""&&original.Managed,"test install");
    var progress=new Progress<string>();
    var keep=Child(root,"CHANGELOG.md");var oldDoc=Hash(keep);var log=Child(root,@"BepInEx\plugins\SupermarketSimulatorVR\openxr_loader.dll");
    var priorHash=Hash(log);
    using(var locked=File.Open(key,FileMode.Open,FileAccess.Read,FileShare.Read)){
        try{Execute(original,candidate,"Update",testZip,progress,default).GetAwaiter().GetResult();throw new Exception("lock ignored");}
        catch(Exception err) when(err is IOException or UnauthorizedAccessException){}
    }
    Require(Hash(log)==priorHash&&Hash(key)==p.Key&&Inspect(1,root)==original,"rollback on lock");
    Execute(original,candidate,"Update",null,progress,default).GetAwaiter().GetResult();
    var updated=Inspect(1,root);
    Require(updated.Managed&&updated.Tag==candidate.Tag&&Hash(keep)==oldDoc&&Hash(log)!=priorHash,"new release did not persist");
    uninstall=Resolve(1,false,candidate.Tag).GetAwaiter().GetResult();
    Require(uninstall.Key==Hash(key),"new release identity");
    Console.WriteLine("Unlisted Supermarket release, lock rollback and persisted detection PASS");
 }
 if(p.Id==1)Execute(Inspect(1,root),uninstall,"Uninstall",null,new Progress<string>(),default).GetAwaiter().GetResult();
 else Apply(p,stage,root,"Uninstall");
 Require(!File.Exists(key)&&File.ReadAllText(ini)=="personal"&&File.ReadAllText(sentinel)=="keep","remove");
 File.WriteAllText(key,"foreign");try{Apply(p,stage,root,"Install");throw new Exception("conflict");}catch(IOException){}
 Require(File.ReadAllText(key)=="foreign","conflict");
 }else Require(Directory.EnumerateFiles(stage,"*",SearchOption.AllDirectories).Any(f=>Path.GetFileName(f)==Path.GetFileName(p.Comp?CompanionKey:Games[p.Id].Key)&&Hash(f)==p.Key),"key");
 }finally{Clean(stage);}
 }
  foreach(var bad in new[]{@"..\file",@"C:\root",@"folder\..\file","file:data"})try{Child(Data,bad);throw new Exception("unsafe path");}catch(InvalidDataException){}
 Console.WriteLine("PASS");
 if(Path.GetDirectoryName(Data)==Path.GetDirectoryName(packages)&&Regex.IsMatch(Path.GetFileName(Data),"^Test-[0-9a-f]{32}$"))Directory.Delete(Data,true);
 }
}
#endif












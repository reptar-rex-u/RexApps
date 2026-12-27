using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RexApps;

internal class Checks
{
    static void Require(bool success,string why)
    {
        if (!success) throw new Exception(why);
    }
    static void Reject(Action action)
    {
        try {action();} catch (UserError) {return;}
        throw new Exception("Expected operation to be rejected");
    }
    static void Core(string root)
    {
        Require(Entry.Compare("0.95.0-beta.12","0.95.0-beta.2","recomp")>0,"beta sorting");
        Require(Entry.Compare("1.82.2","139.1.82.2","brave")==0,"Brave version");
        Require(Entry.Compare("2609b","2609","dolphin")>0,"Dolphin suffix");
        var desk=Product.All[0];
        var vault=new Vault(root);
        const string sample="DEMO-12345-not-a-real-key";
        vault.Put(desk,sample);
        Require(vault.Get(desk)==sample && !File.ReadAllText(Path.Combine(root,"friends.bin")).Contains(sample),"DPAPI");
        vault.Remove(desk);
        Require(!vault.Has(desk),"remove key");
        Reject(()=>Vault.Parse("test\nwrong"));
        var url=new Uri("https://rexdesk-updates.reptarrexu.workers.dev/win-friends/latest.yml");
        var feed="version: 1.2.3\npath: RexDesk-Friends-Setup-1.2.3.exe\nsha512: "+Convert.ToBase64String(new byte[64]);
        var release=Feeds.Yaml(desk,url,feed);
        Reject(()=>Feeds.Yaml(desk,url,feed.Replace("Friends-","")));
        Require(Feeds.Allowed(desk,release.Url) && !Feeds.Allowed(desk,new Uri("https://example.com/other")),"host boundary");
        Reject(()=>Feeds.Validate(release,new byte[]{0}));
        var unknown=new Entry(desk){Local=new("test","1.0","Unknown"),Remote=release};
        Require(unknown.Action==null,"unknown edition");
        var app=Product.All.Single(x=>x.Id=="rexyts");
        var asset=new { name="RexYTS-0.3.0-win-x64.zip",url="https://api.github.com/repos/reptar-rex-u/RexYTS/releases/assets/1",size=300,digest="sha256:"+new string('f',64) };
        var wrong=new[] {asset with {name="RexYTS-0.3.0-arm64.zip"},asset with {name="RexYTS-0.2.0-win-x64.zip"},asset with {name="RexYTS-source.zip"}};
        JsonElement ReleaseWith(params object[] assets)=>JsonSerializer.SerializeToElement(new {draft=false,tag_name="v0.3.0",assets});
        var setup=asset with { name="RexApps-Setup-2.0.0.exe",url="https://api.github.com/repos/reptar-rex-u/RexApps/releases/assets/2" };
        var exe=setup with { name="RexApps.exe",url="https://api.github.com/repos/reptar-rex-u/RexApps/releases/assets/3" };
        JsonElement HubRelease(bool prerelease,params object[] assets)=>
            JsonSerializer.SerializeToElement(new {draft=false,prerelease,tag_name="v2.0.0",assets});
        Reject(()=>Feeds.GitHub(Feeds.Hub,HubRelease(true,setup)));
        Reject(()=>Feeds.GitHub(Feeds.Standalone,HubRelease(true,exe)));
        Reject(()=>Feeds.GitHub(Feeds.Hub,HubRelease(false,exe,setup with {name="RexApps-Setup-1.2.0.exe"})));
        Reject(()=>Feeds.GitHub(Feeds.Hub,HubRelease(false,setup with {digest=""})));
        Require(Feeds.GitHub(Feeds.Hub,HubRelease(false,exe,setup)).Url.AbsoluteUri==setup.url,"stable setup");
        Require(Feeds.GitHub(Feeds.Standalone,HubRelease(false,setup,exe)).Url.AbsoluteUri==exe.url,"standalone release");
        Console.WriteLine("PASS stable release selection for installed and standalone RexApps");
        Reject(()=>Feeds.GitHub(app,ReleaseWith(wrong)));
        var next=Feeds.GitHub(app,ReleaseWith(wrong.Append(asset).ToArray()));
        Require(new Entry(app){Remote=next,Local=new("RexYTS.exe","")}.Action=="Update","legacy update");
        Require(new Entry(app){Remote=next,Local=new("RexYTS.exe","0.3.0")}.Action==null,"no repeat update");
        Require(!Feeds.Allowed(Requirement.VC.Package,new Uri("https://aka.ms.example.org/download")),"unexpected redirect");
        Require(!Feeds.Allowed(Requirement.Web.Package,new Uri("http://go.microsoft.com/")),"no HTTP");
        Require(Requirement.For(app) is { Optional:true } && !Requirement.Web.Optional && !Requirement.VC.Optional,"requirement policy");
        var zip=Path.Combine(root,"test.zip");
        using (var z=ZipFile.Open(zip,ZipArchiveMode.Create))
        {
            foreach (var name in new[]{"nested/RexYTS.exe","nested/data/info","nested/portable.txt","nested/other.dll"})
            {
                using var stream=new StreamWriter(z.CreateEntry(name).Open());
                stream.Write("new");
            }
        }
        var path=Installer.Extract(zip,Path.Combine(root,"extract"),app,default);
        string target=Path.Combine(root,"target");
        string At(string name)=>Path.Combine(target,name);
        Directory.CreateDirectory(At("data"));
        File.WriteAllText(At(@"data\info"),"mine");
        File.WriteAllText(At("portable.txt"),"keep");
        File.WriteAllText(At("RexYTS.exe"),"before");
        File.WriteAllText(At("unrelated"),"other");
        Directory.CreateDirectory(At("rexapps-version.txt"));
        try {Installer.Apply(path,target,"2");throw new Exception("Expected failed version write");}
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException) {}
        Require(File.ReadAllText(At("RexYTS.exe"))=="before" && !File.Exists(At("other.dll")),"rollback");
        Directory.Delete(At("rexapps-version.txt"));
        Installer.Apply(path,target,"2");
        Require(File.ReadAllText(At("RexYTS.exe"))=="new" && File.ReadAllText(At(@"data\info"))=="mine"
            && File.ReadAllText(At("portable.txt"))=="keep" && File.ReadAllText(At("unrelated"))=="other","archive update");
        Reject(()=>Installer.Under(target,@"..\outside.txt"));
        Console.WriteLine("PASS key protection, versions, feed policy, archive preservation and rollback");
    }

    static void Capture(Window win,string path)
    {
        win.UpdateLayout();
        win.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        var surface=(FrameworkElement)win.Content;
        var bitmap=new RenderTargetBitmap((int)surface.ActualWidth,(int)surface.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create(path);
        encoder.Save(stream);
    }
    static IEnumerable<T> Descendants<T>(DependencyObject parent) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is T element) yield return element;
            foreach(var obj in Descendants<T>(child)) yield return obj;
        }
    }
    static void Screens(string dest)
    {
        var app=new App(resourcesOnly:true);
        app.InitializeComponent();
        var shell=new Shell(new Preferences(),false) {ShowInTaskbar=false,ShowActivated=false,Left=-12000,Top=-12000,WindowStartupLocation=WindowStartupLocation.Manual};
        shell.Show();
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var entries=(Entry[])typeof(Shell).GetField("entries",flags)!.GetValue(shell)!;
        foreach(var e in entries)
        {
            e.Missing=e.App.Key!="";
            if (!e.Missing) e.Remote=new("1.2.0",new Uri("https://example.org"));
        }
        entries[1].Missing=false;
        entries[1].Local=new("RexNotes.exe","0.1.17");
        entries[1].Remote=new("0.1.17",new Uri("https://example.org"));
        entries[3].Local=new("RexHides.exe","1.1.0");
        void Tab(string target)
        {
            Descendants<Button>(shell).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==target).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            shell.UpdateLayout();
        }
        Tab("All apps");
        Capture(shell,Path.Combine(dest,"Library.png"));
        var search=Descendants<TextBox>(shell).Single();
        search.Text="Dolphin";
        shell.UpdateLayout();
        Require(Descendants<TextBlock>(shell).Any(t=>t.Text=="Dolphin") && !Descendants<TextBlock>(shell).Any(t=>t.Text=="Brave"),"search");
        Tab("Keys");
        Capture(shell,Path.Combine(dest,"Keys.png"));
        foreach(var e in entries) e.RequirementReady=false;
        Tab("Requirements");
        Capture(shell,Path.Combine(dest,"Requirements.png"));
        Require(Descendants<Button>(shell).Count(b=>System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Install "))==3,"missing requirements");
        foreach(var e in entries) e.RequirementReady=true;
        Tab("Requirements");
        Require(!Descendants<Button>(shell).Any(b=>System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Install ")),"skip installed prerequisites");
        Tab("Settings");
        Tab("Activity");
        Tab("Updates");
        Tab("All apps");
        shell.Width=850;
        Capture(shell,Path.Combine(dest,"Narrow.png"));
        var popup=new Prompt(shell,"Update RexHides?","Update RexHides from 1.1.0 to 1.2.0.\n\nThis affects the real app on your PC.");
        popup.Action("Cancel",popup.Close);
        popup.Action("Update",popup.Accept,true);
        popup.ShowInTaskbar=false;
        popup.ShowActivated=false;
        popup.Show();
        Capture(popup,Path.Combine(dest,"Prompt.png"));
        popup.Close();
        shell.Close();
        Console.WriteLine("PASS window, navigation, search and dialogs");
    }
    static async Task Live(string root)
    {
        using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        foreach (var p in Product.All.Where(x=>x.Key==""))
        {
            try
            {
                var release=await Feeds.Check(p,"",ct.Token);
                Console.WriteLine(p.Name+" "+release.Version);
                if (p.Id is "rexrain" or "dolphin")
                {
                    var file=Path.Combine(root,p.Id+(p.Id=="dolphin"?".7z":".zip"));
                    await Feeds.Download(p,release,"",file,new Progress<double>(),ct.Token);
                    Installer.Extract(file,Path.Combine(root,p.Id),p,ct.Token);
                    Console.WriteLine("PASS download and extract "+p.Name);
                }
            }
            catch(Exception ex) {Console.WriteLine("FAIL "+p.Id+" "+ex.GetType().Name+" "+ex.Message);}
        }
    }
    static void Packages(string root,string oldZip,string newZip)
    {
        var app=Product.All.Single(x=>x.Id=="rexyts");
        var folder=Path.Combine(root,"YTS test");
        void Install(string zip,string version)
        {
            var unpack=Path.Combine(root,version);
            var source=Installer.Extract(zip,unpack,app,default);
            Installer.ValidateYts(unpack,source,version);
            Reject(()=>Installer.ValidateYts(unpack,source,"9.9.9"));
            Installer.Apply(source,folder,version,true);
            Require(Detection.YtsVersion(Path.Combine(folder,app.Exe))==version,"installed version "+version);
        }
        Install(oldZip,"0.2.0");
        Directory.CreateDirectory(Path.Combine(folder,"data"));
        File.WriteAllText(Path.Combine(folder,"portable.txt"),"keep");
        File.WriteAllText(Path.Combine(folder,@"data\rexyts.db"),"my lists");
        File.WriteAllText(Path.Combine(folder,@"_internal\obsolete.dll"),"old");
        Install(newZip,"0.3.0");
        Require(!File.Exists(Path.Combine(folder,@"_internal\obsolete.dll")) &&
            File.ReadAllText(Path.Combine(folder,@"data\rexyts.db"))=="my lists" &&
            File.ReadAllText(Path.Combine(folder,"portable.txt"))=="keep","runtime swap and data retention");
        var exe=Path.Combine(folder,app.Exe);
        File.WriteAllText(Path.Combine(folder,"rexapps-version.txt"),"0.2.0");
        Require(Detection.YtsVersion(exe)=="0.3.0","stamped version beats stale marker");
        string files=Path.Combine(root,"0.3.0");
        File.Delete(Path.Combine(files,@"_internal\python314.dll"));
        Reject(()=>Installer.ValidateYts(files,files,"0.3.0"));
        using (var locked=File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.None))
        {
            try {Installer.Apply(Path.Combine(root,"0.2.0"),folder,"0.2.0",true); throw new Exception("failed install expected");}
            catch(IOException) {}
        }
        Require(Detection.YtsVersion(exe)=="0.3.0" && File.Exists(Path.Combine(folder,@"_internal\python314.dll")) &&
            !Directory.Exists(Path.Combine(folder,".rexapps-backup")),"runtime rollback");
        Console.WriteLine("PASS real RexYTS install, upgrade, detection, incomplete runtime rejection and rollback");
    }
    static async Task Dependencies(string root)
    {
        using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        foreach (var item in new[]{Requirement.VC,Requirement.Web,Requirement.VPN})
        {
            var target=Path.Combine(root,item.Package.Id+".exe");
            Console.WriteLine(item.Package.Name+" detected = "+item.Installed());
            await Feeds.Download(item.Package,new Release("",item.Download),"",target,new Progress<double>(),ct.Token);
            Installer.VerifyPublisher(item.Package,target);
            if (item==Requirement.VPN) Reject(()=>Installer.VerifyPublisher(Requirement.VC.Package,target));
            Console.WriteLine("PASS verified download and signature for "+item.Package.Name);
        }
    }
    [STAThread]
    static void Main(string[] args)
    {
        var root=Directory.CreateTempSubdirectory("RexApps-Checks-").FullName;
        try
        {
            Core(root);
            if (Array.IndexOf(args,"--yts") is int y && y>=0) Packages(root,args[y+1],args[y+2]);
            if (args.Contains("--dependencies")) Dependencies(root).GetAwaiter().GetResult();
            if(args.Contains("--public")) Live(root).GetAwaiter().GetResult();
            Screens(Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"out","review")).FullName);
        }
        finally {Directory.Delete(root,true);}
    }
}

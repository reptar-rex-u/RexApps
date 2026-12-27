namespace RexApps;

internal sealed partial class Shell
{
    void Line(string title,string note,FrameworkElement? actions=null,FrameworkElement? icon=null)
    {
        FrameworkElement item=Stack(Label(title,15,"Text",true),Label(note,13,"Muted").Pad(top:4));
        if (icon!=null) item=Split(item,icon.Pad(right:14),Dock.Left);
        if (actions!=null) item=Split(item,actions.Pad(left:14));
        content.Children.Add(Frame(item).Pad(right:10,bottom:10));
    }
    void KeysView()
    {
        sub.Text="Private downloads for this Windows account";
        foreach(var e in entries.Where(e=>e.App.Key!=""))
        {
            var p=e.App;
            var actions=Row();
            if (keys.Has(p)) actions.Children.Add(Btn("Remove",()=>Remove(e),"Clear","Danger").Pad(right:5));
            actions.Children.Add(Btn(keys.Has(p)?"Replace":"Add key",()=>EditKey(e),"Selected","Action"));
            var status=e.Checking ? "Checking…" : !keys.Has(p) ? "Missing" : e.KeyStatus;
            Line(p.Name,p.Key+".key   ·   "+status+(e.Error==""?"":"\n"+e.Error),actions,Art(p.Id,42,p));
        }
        content.Children.Add(Label("Keys are encrypted for your Windows account and used only to contact the corresponding download service. Original key files stay where you keep them.",13,"Muted").Pad(3,8,22,16));
        if (LegacyFiles().Any())
            Line("From RexApps 1.x","Only missing keys and an unset Dolphin location will be copied.",Btn("Import",Import));
    }
    static IEnumerable<string> LegacyFiles()=>new[]{"friends.key","notes.key","messages.key","Dolphin.exe.path"}
        .Where(n=>File.Exists(Path.Combine(Locations.Legacy,n)));
    void Import()
    {
        if (busy || loading) {WaitNotice(); return;}
        if (!Prompt.Ask(this,"Import from RexApps 1.x?","Copy missing keys and the saved Dolphin path from the old installation? Private feeds will be checked using those keys. Your original files will stay in place.","Import")) return;
        try
        {
            foreach (var name in LegacyFiles())
            {
                var path=Path.Combine(Locations.Legacy,name);
                if (name=="Dolphin.exe.path")
                {
                    if (prefs.Dolphin!="") continue;
                    var value=File.ReadLines(path).FirstOrDefault()?.Trim();
                    if (File.Exists(value) && Path.GetFileName(value).Equals("Dolphin.exe",StringComparison.OrdinalIgnoreCase))
                        prefs.Dolphin=value;
                }
                else
                {
                    var p=Product.All.Single(x=>x.Key==Path.GetFileNameWithoutExtension(name));
                    if (!keys.Has(p)) keys.Put(p,Vault.FromFile(path));
                }
            }
            Record("Legacy import finished");
        }
        catch(Exception ex) {Prompt.Notice(this,"Couldn’t finish importing",Feeds.Explain(ex));}
        _=Refresh(true);
    }
    void WaitNotice()=>Prompt.Notice(this,"Please wait","Finish the current operation and try again.");
    void EditKey(Entry e)
    {
        if (busy || e.Checking) { WaitNotice(); return; }
        var p=e.App;
        var popup=new Prompt(this,p.Name+" key",
            "Choose "+p.Key+".key or paste the value below. Save to check it with "+
            (p.Id=="rexmessages"?"GitHub. This preview uses a GitHub token with access to the Personal release.":"the private update service."),"\uE8D7");
        var input=new PasswordBox { MaxLength=4096 };
        Edited(input,"Private key");
        var file=Btn("Choose file",()=>{
            try
            {
                var picker=new OpenFileDialog {Title="Choose "+p.Key+".key", Filter="Key file|*.key|Text file|*.txt"};
                if (picker.ShowDialog(popup)==true)
                {
                    var name=Path.GetFileName(picker.FileName);
                    if (Product.All.Any(x=>x.Key!="" && x.Key!=p.Key && string.Equals(x.Key+".key",name,StringComparison.OrdinalIgnoreCase)))
                        throw new UserError("That file belongs to a different app.");
                    input.Password=Vault.FromFile(picker.FileName);
                }
            }
            catch(Exception ex) { Prompt.Notice(popup,"Couldn’t load key",Feeds.Explain(ex)); }
        });
        popup.Add(Split(input,file.Pad(left:8)));
        popup.Action("Cancel",popup.Close);
        popup.Action("Save & check",()=>{keys.Put(p,input.Password);popup.Accept();},true);
        if (popup.ShowDialog()==true)
        {
            Record(p.Name+" key saved");
            _=Refresh(true,e);
        }
        input.Clear();
    }
    void Remove(Entry e)
    {
        if (busy || e.Checking) {WaitNotice();return;}
        if (!Prompt.Ask(this,"Remove the saved key?","RexApps Preview will lose access to private "+e.App.Name+" downloads. The app and your original file will stay in place.","Remove",true)) return;
        try
        {
            keys.Remove(e.App);
            prefs.Last.Remove(e.App.Id);
            Record(e.App.Name+" key removed");
            e.Remote=null;e.Missing=true;e.Error="";e.KeyStatus="Missing";
            Render();
        }
        catch(Exception ex){Prompt.Notice(this,"Couldn’t remove key",Feeds.Explain(ex));}
    }
    void PickDolphin()
    {
        if (busy || loading) {WaitNotice();return;}
        var picker=new OpenFileDialog {Title="Locate Dolphin.exe",Filter="Dolphin|Dolphin.exe",FileName="Dolphin.exe"};
        if (picker.ShowDialog(this)!=true) return;
        if (!Path.GetFileName(picker.FileName).Equals("Dolphin.exe",StringComparison.OrdinalIgnoreCase) || picker.FileName.StartsWith(@"\\"))
        {Prompt.Notice(this,"Choose Dolphin.exe","Select the Dolphin application on a local drive.");return;}
        prefs.Dolphin=picker.FileName;
        Save();
        _=Refresh(true,entries.Single(x=>x.App.Id=="dolphin"));
    }
    void SettingsView()
    {
        sub.Text="RexApps Preview   ·   "+App.Version;
        Line("Check on startup","Look for new versions when you open the library.",
            Btn(prefs.CheckOnLaunch?"On":"Off",()=>{prefs.CheckOnLaunch=!prefs.CheckOnLaunch;Save();Render();},"Selected","Action"));
        Line("Dolphin location",prefs.Dolphin==""?"Detect automatically":prefs.Dolphin,Btn("Locate",PickDolphin));
        if (LegacyFiles().Any()) Line("RexApps 1.x","Copy missing keys and the Dolphin path.",Btn("Import",Import));
        Line("Preview updates","Check for newer 2.0 preview installers. Automatic installation requires matching signatures.",
            Btn("Check",CheckPreview));
        Line("Download cache","Remove leftover preview downloads. Apps and keys stay in place.",
            Btn("Clear cache",()=>{
                if (busy) {WaitNotice();return;}
                Installer.Clean(Locations.Cache);
                Prompt.Notice(this,"Download cache",Directory.Exists(Locations.Cache)?"Some files are still in use. Try again later.":"Cache cleared.");
            }));
        Line("About this preview","Separate settings, keys and shortcuts. Installing or updating a catalog app changes that app on this PC.",
            Btn("Activity",()=>Go("Activity")));
    }
    void ActivityView()
    {
        sub.Text="Recent activity on this PC";
        var messages=entries.Where(x=>x.Error!="").Select(x=>x.App.Name+"    "+x.Error).Concat(prefs.History).ToArray();
        Line("Support summary","Version, recent actions and check errors. No key values or download addresses.",Btn("Copy",()=>{
            try
            {
                Clipboard.SetText("RexApps Preview "+App.Version+Environment.NewLine+string.Join(Environment.NewLine,messages));
                sub.Text="Support summary copied";
            }
            catch {sub.Text="Clipboard busy. Try again.";}
        }));
        if (messages.Length==0) content.Children.Add(Label("No activity yet.",14,"Muted").Pad(top:10));
        foreach (var text in messages) content.Children.Add(Label(text,14,"Muted").Pad(5,8,14,8));
    }
    void Details(Entry e)
    {
        var p=e.App;
        var details=p.Description+"\n\n"+(e.Local==null?"Not installed":"Installed "+e.Local.Version+"  "+e.Local.Edition+"\n"+e.Local.Path);
        if (prefs.Last.TryGetValue(p.Id,out var cached))
            details+="\n\n"+(e.Remote==null?"Last known release":"Available")+"  "+cached.Version+"\nChecked "+cached.Checked.ToString("g");
        if (e.Remote?.Size>0) details+=$"\nDownload size  {e.Remote.Size/1048576d:0.0} MB";
        if (e.Unknown) details+="\n\nEdition unknown. Automatic replacement is disabled.";
        if (p.SelfManaged && e.Local!=null) details+="\n\nUse this app’s own updater for new versions.";
        if (e.Missing) details+="\n\nAdd "+p.Key+".key to check for updates.";
        details+="\n\n"+Requirement.Description(p);
        if (Requirement.For(p) is Requirement dep) details+="\n"+dep.Package.Name+"   ·   "+RequirementStatus(e,dep);
        if (e.Error!="") details+="\n\n"+e.Error;
        var dialog=new Prompt(this,p.Name,details);
        if (e.Error!="") dialog.Action("Retry",()=>{dialog.Close();_=Refresh(true,e);});
        dialog.Action("Done",dialog.Accept,true);
        dialog.ShowDialog();
    }
    void Open(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path)) throw new UserError("The file has moved. Refresh the library.");
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true,WorkingDirectory=Directory.Exists(path)?path:Path.GetDirectoryName(path)!});
        }
        catch (Exception ex) {Prompt.Notice(this,"Couldn’t open item",Feeds.Explain(ex));}
    }
}

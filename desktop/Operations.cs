namespace RexApps;

internal sealed partial class Shell
{
    async Task Refresh(bool online,Entry? one=null)
    {
        if (busy || lifetime.IsCancellationRequested || (one==null ? loading : one.Checking)) return;
        var targets=one==null?entries:[one];
        loading=true;
        foreach(var e in targets)
        {
            e.Checking=true;
            e.Error="";
            e.Remote=null;
            e.Missing=e.App.Key!="" && !keys.Has(e.App);
            e.KeyStatus=e.Missing?"Missing":"Saved";
        }
        Render();
        await Task.WhenAll(targets.Select(async e=>
        {
            var p=e.App;
            try
            {
                e.Local=await Task.Run(()=>Detection.Find(p,prefs.Dolphin));
                if (Requirement.For(p) is Requirement requirement)
                    e.RequirementReady=await Task.Run(requirement.Installed);
                if (p.Id=="surfshark")
                    entries.Single(x=>x.App.Id=="rexyts").RequirementReady=e.Local is {Path.Length:>0};
                if (!lifetime.IsCancellationRequested) Render();
                if (!online || e.Missing) return;
                await slots.WaitAsync(lifetime.Token);
                try
                {
                    using var ct=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    ct.CancelAfter(TimeSpan.FromSeconds(18));
                    var key=keys.Get(p);
                    var release=await Task.Run(()=>Feeds.Check(p,key,ct.Token),ct.Token);
                    e.Remote=release;
                    prefs.Last[p.Id]=new(release.Version,DateTime.Now);
                    e.KeyStatus="Valid";
                }
                finally {slots.Release();}
            }
            catch(Exception ex)
            {
                e.Error=Feeds.Explain(ex);
                e.KeyStatus=ex is CryptographicException?"Reimport key":e.Error.StartsWith("Key rejected")?"Rejected":"Couldn’t check";
            }
            finally
            {
                e.Checking=false;
                if (!lifetime.IsCancellationRequested) Render();
            }
        }));
        if (lifetime.IsCancellationRequested) return;
        loading=entries.Any(x=>x.Checking);
        Save();
        Render();
    }

    async void CheckHub()
    {
        if (busy || loading) {WaitNotice();return;}
        busy=true;
        sub.Text="Checking for RexApps updates…";
        var standalone=!string.Equals(Environment.ProcessPath,Path.Combine(Locations.Legacy,"RexApps.exe"),StringComparison.OrdinalIgnoreCase);
        var product=standalone ? Feeds.Standalone : Feeds.Hub;
        Release? result=null;
        bool saveOnly=standalone;
        try
        {
            using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            result=await Feeds.Check(product,"",ct.Token);
            if (Entry.Compare(result.Version,App.Version,product.Id)<=0)
            {
                result=null;
                Prompt.Notice(this,"Up to date","You have the latest stable version of RexApps.");
            }
            else if (!standalone) saveOnly=!await Task.Run(Installer.SignedHub);
        }
        catch(Exception ex){Prompt.Notice(this,"RexApps updates",Feeds.Explain(ex));return;}
        finally {busy=false;Render();}
        if (result!=null) Confirm(new Entry(product){Remote=result,Local=new(Environment.ProcessPath!,App.Version)},saveOnly);
    }

    async void Confirm(Entry e,bool saveOnly=false)
    {
        if (busy || e.Remote==null || e.Action==null) return;
        var p=e.App;
        var target=e.Remote;
        var here=e.Local;
        var folder=here?.Path.Length>0 ? Path.GetDirectoryName(here.Path)! : p.DefaultDir;
        var title=e.Action+" "+p.Name+"?";
        var copy=here==null ? "Install "+p.Name+" "+target.Version+" on this PC." :
            e.LegacyYts ? "Replace the unversioned RexYTS program files with "+target.Version+". Your data and portable settings stay in place." :
            e.Switch ? "Replace your public copy with the "+p.Description+". This changes the installed edition." :
            $"Update {p.Name} from {here.Version} to {target.Version}.";
        if (target.Size>0) copy+=$"\n\nDownload   {target.Size/1048576d:0.0} MB";
        if (p.Archive) copy+="\n\nProgram folder\n"+folder;
        if (p.Id=="dolphin") copy+="\n\nDolphin supplies this archive over HTTPS without a feed checksum.";
        if (saveOnly) copy+=p==Feeds.Standalone
            ? "\n\nSave the new RexApps.exe in a different folder. Close this copy before opening the new one."
            : "\n\nSave the installer, then close RexApps and double-click the installer to update.";
        else if (p==Feeds.Hub) copy+="\n\nRexApps will close and reopen after setup.";
        else copy+="\n\nThis affects the real app on your PC. Save your work and close it before continuing.";
        var dep=Requirement.For(p);
        bool include=dep!=null && e.RequirementReady!=true;
        if (dep!=null)
        {
            copy+="\n\n"+dep.Purpose;
            if (include) copy+="\n\nSetup will first download and verify "+dep.Package.Name+". Windows may ask for permission.";
        }
        if (include && dep!.Optional)
        {
            var question=new Prompt(this,title,copy);
            question.Action("Cancel",question.Close);
            question.Action("RexYTS only",()=>{include=false;question.Accept();});
            question.Action("Install both",question.Accept,true);
            if (question.ShowDialog()!=true) return;
        }
        else if (!Prompt.Ask(this,title,copy,saveOnly?"Save download":e.Action,e.Switch)) return;
        string? destination=null;
        if (saveOnly)
        {
            var dialog=new SaveFileDialog {
                Title="Save RexApps "+target.Version, Filter="Windows application|*.exe",
                FileName=p==Feeds.Standalone?"RexApps.exe":"RexApps-Setup-"+target.Version+".exe",
                OverwritePrompt=false
            };
            if (dialog.ShowDialog(this)!=true) return;
            destination=dialog.FileName;
            if (File.Exists(destination) || !destination.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
            {
                Prompt.Notice(this,"Choose a new file","Save the EXE under a new name or in a different folder.");
                return;
            }
        }
        if (e.Remote!=target || e.Local!=here || e.Checking || busy) return;
        busy=true;
        Render();
        var stage=Path.Combine(Locations.Cache,Guid.NewGuid().ToString("N"));
        var package=Path.Combine(stage,p.Archive ? "package"+(p.Id=="dolphin"?".7z":".zip") : p.Folder+"-Setup.exe");
        using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(45));
        var state=Label("Downloading "+p.Name,14,"Text",true);
        var cancel=Btn("Cancel",ct.Cancel);
        var bar=Frame(new Grid(),"Action",0,3,"Clear");
        bar.Width=0;
        bar.HorizontalAlignment=HorizontalAlignment.Left;
        var track=Frame(bar,"Line",0,3,"Clear");
        track.Height=5;
        job.Children.Add(Frame(Stack(Split(state,cancel),track.Pad(top:9)),"Rail",16,0));
        var progress=new Progress<double>(value=>{
            if (!cancel.IsEnabled) return;
            state.Text="Downloading "+p.Name+(value>=0?"    "+value.ToString("P0"):"…");
            bar.Width=track.ActualWidth*(value>=0?value:0.25);
        });
        string? result=null;
        bool restart=false;
        var log=reports.Begin(p,here,target);
        try
        {
            log.Step("Pre-install checks");
            log.Note(dep==null?"No separate prerequisite configured":
                $"{dep.Package.Name}  |  Ready {e.RequirementReady}  |  Include setup {include}");
            Directory.CreateDirectory(stage);
            if (p!=Feeds.Hub && !saveOnly) Installer.CheckClosed(p,here);
            if (include)
            {
                await Prepare(e,dep!,stage,state,cancel,ct.Token,log);
                state.Text="Downloading "+p.Name;
            }
            log.Step("Check requirements and access");
            if (dep is {Optional:false} && !await Task.Run(dep.Installed))
                throw new UserError(dep.Package.Name+" is missing. Open Requirements to install it.");
            string key=keys.Get(p);
            if (p.Key!="" && key=="") throw new UserError("Add a key before downloading.");
            log.Step("Download "+p.Name);
            await Task.Run(()=>Feeds.Download(p,target,key,package,progress,ct.Token,log));
            if (destination!=null)
            {
                ct.Token.ThrowIfCancellationRequested();
                cancel.IsEnabled=false;
                log.Step("Save verified update");
                state.Text="Saving RexApps";
                await Task.Run(()=>File.Move(package,destination));
                log.Finish("Download saved");
                Record("Saved RexApps "+target.Version);
                Prompt.Notice(this,"Download verified",p==Feeds.Standalone?
                    "Close RexApps and open the new EXE.\n\n"+destination:
                    "Close RexApps and run the saved installer.\n\n"+destination);
                return;
            }
            state.Text=p.Archive?"Unpacking "+p.Name:"Checking "+p.Name;
            log.Step(p.Archive?"Extract and validate archive":"Check installer");
            var source=p.Archive ? await Task.Run(()=>Installer.Extract(package,Path.Combine(stage,"files"),p,ct.Token)) : "";
            if (p.Id=="rexyts") Installer.ValidateYts(Path.Combine(stage,"files"),source,target.Version);
            await Task.Run(()=>Installer.VerifyPublisher(p,package));
            if (p!=Feeds.Hub)
            {
                log.Step("Recheck existing installation");
                var fresh=await Task.Run(()=>Detection.Find(p,prefs.Dolphin));
                log.Detected("Before setup",fresh);
                if (fresh!=here) throw new UserError("Your installation changed during the download. Refresh and try again.");
                Installer.CheckClosed(p,here);
            }
            ct.Token.ThrowIfCancellationRequested();
            cancel.IsEnabled=false;
            state.Text="Installing "+p.Name;
            bar.Width=track.ActualWidth;
            if (p.Archive)
            {
                log.Step("Apply archive");
                if (here!=null && here.Path=="") throw new UserError("Cannot confirm the program folder.");
                await Task.Run(()=>Installer.Apply(source,folder,target.Version,p.Id=="rexyts"));
                try { Installer.Shortcut(p,Path.Combine(folder,p.Exe)); }
                catch { Record(p.Name+" shortcut could not be created"); }
                result=p.Name+" "+target.Version+" installed";
            }
            else
            {
                result=await Installer.RunSetup(p,package,target,log);
                restart=p==Feeds.Hub;
            }
            log.Finish(restart?"Update started":result.StartsWith("Restart Windows")?"Restart required":"Installed");
            Record(result);
        }
        catch(OperationCanceledException)
        {
            log.Finish(ct.IsCancellationRequested?"Stopped or timed out":"Download interrupted");
            Record(p.Name+" download stopped");
            result="Download stopped. "+p.Name+" was not installed or updated.";
        }
        catch(Exception ex) { ShowFailure(log,ex); }
        finally
        {
            if (!restart) await Task.Run(()=>Installer.Clean(stage));
            job.Children.Clear();
            busy=false;
            Render();
        }
        if (restart){Close();return;}
        if (result!=null) { Prompt.Notice(this,p.Name,result);await Refresh(true,e); }
    }
}

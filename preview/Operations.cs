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

    async void CheckPreview()
    {
        if (busy || loading) {WaitNotice();return;}
        busy=true;
        sub.Text="Checking preview releases…";
        Release? result=null;
        try
        {
            using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            result=await Feeds.Check(Feeds.Preview,"",ct.Token);
            if (Entry.Compare(result.Version,App.Version,"preview")<=0)
            {
                result=null;
                Prompt.Notice(this,"Up to date","This preview is current.");
            }
        }
        catch(Exception ex){Prompt.Notice(this,"Preview updates",Feeds.Explain(ex));}
        finally {busy=false;Render();}
        if (result!=null) Confirm(new Entry(Feeds.Preview){Remote=result,Local=new(Environment.ProcessPath!,App.Version)});
    }

    async void Confirm(Entry e)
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
        if (p.Id=="preview") copy+="\n\nRexApps Preview will close and reopen after setup.";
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
        else if (!Prompt.Ask(this,title,copy,e.Action,e.Switch)) return;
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
        try
        {
            Directory.CreateDirectory(stage);
            if (p.Id!="preview") Installer.CheckClosed(p,here);
            if (include)
            {
                await Prepare(e,dep!,stage,state,cancel,ct.Token);
                state.Text="Downloading "+p.Name;
            }
            if (dep is {Optional:false} && !await Task.Run(dep.Installed))
                throw new UserError(dep.Package.Name+" is missing. Open Requirements to install it.");
            string key=keys.Get(p);
            if (p.Key!="" && key=="") throw new UserError("Add a key before downloading.");
            await Task.Run(()=>Feeds.Download(p,target,key,package,progress,ct.Token));
            state.Text=p.Archive?"Unpacking "+p.Name:"Checking "+p.Name;
            var source=p.Archive ? await Task.Run(()=>Installer.Extract(package,Path.Combine(stage,"files"),p,ct.Token)) : "";
            if (p.Id=="rexyts") Installer.ValidateYts(Path.Combine(stage,"files"),source,target.Version);
            await Task.Run(()=>Installer.VerifyPublisher(p,package));
            if (p.Id!="preview")
            {
                var fresh=await Task.Run(()=>Detection.Find(p,prefs.Dolphin));
                if (fresh!=here) throw new UserError("Your installation changed during the download. Refresh and try again.");
                Installer.CheckClosed(p,here);
            }
            ct.Token.ThrowIfCancellationRequested();
            cancel.IsEnabled=false;
            state.Text="Installing "+p.Name;
            bar.Width=track.ActualWidth;
            if (p.Archive)
            {
                if (here!=null && here.Path=="") throw new UserError("Cannot confirm the program folder.");
                await Task.Run(()=>Installer.Apply(source,folder,target.Version,p.Id=="rexyts"));
                try { Installer.Shortcut(p,Path.Combine(folder,p.Exe)); }
                catch { Record(p.Name+" shortcut could not be created"); }
                result=p.Name+" "+target.Version+" installed";
            }
            else
            {
                result=await Installer.RunSetup(p,package,target);
                restart=p.Id=="preview";
            }
            Record(result);
        }
        catch(OperationCanceledException){Record(p.Name+" download stopped");result="Download stopped. "+p.Name+" was not installed or updated.";}
        catch(Exception ex)
        {
            var reason=Feeds.Explain(ex);
            Record(p.Name+"  ·  "+reason);
            Prompt.Notice(this,p.Name+" installation stopped",reason);
        }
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

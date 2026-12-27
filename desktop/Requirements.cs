namespace RexApps;

internal record Requirement(Product Package,Uri Download,string Purpose,bool Optional=false)
{
    public static readonly Requirement VC = new(
        new("vc64","Microsoft Visual C++ v14 (x64)","","","vc_redist.x64.exe"),
        new("https://aka.ms/vc14/vc_redist.x64.exe"), "Required to run the 64-bit Windows build of Dolphin.");
    public static readonly Requirement Web = new(
        new("webview","Microsoft Edge WebView2 Runtime","","","MicrosoftEdgeWebview2Setup.exe"),
        new("https://go.microsoft.com/fwlink/p/?LinkId=2124703"), "Recomp Launcher uses WebView2 for its window.");
    public static readonly Requirement VPN = new(
        Product.All.Single(p=>p.Id=="surfshark"),
        new("https://downloads.surfshark.com/windows/latest/SurfsharkSetup.exe"),
        "RexYTS includes Python and Qt. Online browsing requires a connected Surfshark VPN and an active account. You can install RexYTS separately.",true);

    public static Requirement? For(Product product)=>product.Id switch {
        "rexyts"=>VPN, "dolphin"=>VC, "recomp"=>Web, _=>null
    };
    public static string Description(Product p)=>For(p)?.Purpose ?? p.Id switch {
        "rexdesk" or "rexnotes"=>"The installer includes Electron and Node.js. A private download key is required.",
        "rexmessages"=>"Electron and Node.js are included. After installation, pair Google Messages with your Android phone.",
        "rexhides"=>"The Windows build includes its .NET runtime.",
        "rexrain"=>"The Windows build includes its C++ runtime. RexControls is optional.",
        "surfshark"=>"Use the official installer for VPN components. Sign in to an active Surfshark account to connect.",
        "brave"=>"The standalone installer includes the browser runtime.",
        _=>"No separate runtime identified."
    };

    static bool HasWebView(RegistryHive hive,RegistryView view)
    {
        using var root=RegistryKey.OpenBaseKey(hive,view);
        using var key=root.OpenSubKey(@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}");
        return Version.TryParse(key?.GetValue("pv") as string,out var version) && version.Major>0;
    }
    static bool HasVC()
    {
        using var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        using var key=root.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
        if (key?.GetValue("Installed") is not 1 || key.GetValue("Major") is not 14) return false;
        return new[]{"vcruntime140.dll","vcruntime140_1.dll","msvcp140.dll","msvcp140_atomic_wait.dll"}
            .All(name=>File.Exists(Path.Combine(Environment.SystemDirectory,name)));
    }

    public bool Installed()=>Package.Id switch {
        "vc64"=>HasVC(),
        "webview"=>HasWebView(RegistryHive.LocalMachine,RegistryView.Registry32) ||
            HasWebView(RegistryHive.CurrentUser,RegistryView.Registry64),
        "surfshark"=>Detection.Find(Package,"") is {Path.Length:>0},
        _=>throw new InvalidOperationException()
    };

    public async Task Run(string path,InstallLog log)
    {
        var start=new ProcessStartInfo(path) {UseShellExecute=true, WorkingDirectory=Path.GetDirectoryName(path)!};
        if (this==Web) start.Arguments="/install";
        if (this==VC) start.Arguments="/install /norestart";
        if (this==VPN) start.Verb="runas";
        log.Step("Launch "+Package.Name);
        var clock=Stopwatch.StartNew();
        using var proc=Process.Start(start) ?? throw new UserError("The prerequisite installer could not start.");
        log.Step("Waiting for "+Package.Name);
        await proc.WaitForExitAsync();
        log.ExitCode(proc.ExitCode,clock.Elapsed);
        if (proc.ExitCode is 3010 or 1641)
            throw new UserError("Restart Windows to finish setting up "+Package.Name+", then retry.");
        log.Step("Confirm "+Package.Name);
        if (!await Task.Run(Installed))
            throw new UserError(Package.Name+" is still missing. Setup was canceled or failed. Retry from Requirements.");
    }
}

internal sealed partial class Shell
{
    void RequirementsView()
    {
        sub.Text="Windows components and app requirements";
        foreach (var e in entries.OrderBy(x=>Requirement.For(x.App)==null))
        {
            var dep=Requirement.For(e.App);
            var actions=dep==null?null:NeedButton(e,dep);
            string text=Requirement.Description(e.App);
            if (dep!=null) text=dep.Package.Name+"   ·   "+RequirementStatus(e,dep)+"\n"+text;
            Line(e.App.Name,text,actions,Art(e.App.Id,42,e.App));
        }
    }
    static string RequirementStatus(Entry e,Requirement dep) => e.RequirementReady switch {
        true=>"Installed", false=>dep.Optional?"Needed for online use":"Missing", _=>e.Checking?"Checking…":"Check again"
    };
    Button? NeedButton(Entry e,Requirement dep)
    {
        if (e.RequirementReady==true) return null;
        var button=Btn("Install",()=>InstallRequirement(e,dep),"Selected","Action");
        button.IsEnabled=!busy && !e.Checking && e.RequirementReady==false;
        AutomationProperties.SetName(button,"Install "+dep.Package.Name);
        return button;
    }
    async void InstallRequirement(Entry e,Requirement dep)
    {
        if (busy || e.Checking) return;
        if (!Prompt.Ask(this,"Install "+dep.Package.Name+"?",dep.Purpose+
            "\n\nRexApps will download the publisher’s installer, check its signature and start setup. Windows may ask for permission.","Install")) return;
        if (busy) return;
        busy=true;
        Render();
        var stage=Path.Combine(Locations.Cache,Guid.NewGuid().ToString("N"));
        using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(30));
        var label=Label("",14,"Text",true);
        var cancel=Btn("Cancel",ct.Cancel);
        job.Children.Add(Frame(Split(label,cancel),"Rail",16,0));
        var log=reports.Begin(dep.Package,null,null,true);
        try
        {
            Directory.CreateDirectory(stage);
            await Prepare(e,dep,stage,label,cancel,ct.Token,log);
            log.Finish("Installed");
            Prompt.Notice(this,"Ready",dep.Package.Name+" is installed.");
        }
        catch (OperationCanceledException) {log.Finish("Stopped or timed out");Record("Stopped "+dep.Package.Name+" download");}
        catch (Exception ex) {ShowFailure(log,ex);}
        finally
        {
            Installer.Clean(stage);
            job.Children.Clear();
            busy=false;
            Render();
        }
    }

    async Task Prepare(Entry entry,Requirement dep,string stage,TextBlock state,Button cancel,CancellationToken ct,InstallLog log)
    {
        var p=dep.Package;
        log.Step("Check "+p.Name);
        if (await Task.Run(dep.Installed)) {log.Note("Already installed");entry.RequirementReady=true;return;}
        log.Step("Download "+p.Name);
        state.Text="Downloading "+p.Name;
        string folder=Path.Combine(stage,"dependency");
        Directory.CreateDirectory(folder);
        string target=Path.Combine(folder,dep==Requirement.VPN?"SurfsharkSetup.exe":p.Exe);
        bool downloading=true;
        var progress=new Progress<double>(value=>{
            if (downloading && value>=0) state.Text="Downloading "+p.Name+"   "+value.ToString("P0");
        });
        await Task.Run(()=>Feeds.Download(p,new Release("",dep.Download),"",target,progress,ct,log));
        downloading=false;
        state.Text="Checking "+p.Name;
        log.Step("Verify "+p.Name+" signature");
        await Task.Run(()=>Installer.VerifyPublisher(p,target));
        ct.ThrowIfCancellationRequested();
        cancel.IsEnabled=false;
        state.Text="Complete "+p.Name+" setup to continue";
        await dep.Run(target,log);
        log.Note(p.Name+" detected");
        entry.RequirementReady=true;
        Record(p.Name+" installed");
        if (dep==Requirement.VPN)
            entries.Single(x=>x.App.Id=="surfshark").Local=await Task.Run(()=>Detection.Find(p,""));
        cancel.IsEnabled=true;
    }
}

using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RexApps;

// Store the report separately from preferences and keys. No raw exception messages,
// process output, command lines, folder names or request details belong in a report.
internal sealed record InstallReport(string AppName, DateTimeOffset Started, string EnvironmentInfo)
{
    public string Outcome { get; set; }="No final result";
    public string Stage { get; set; }="Starting";
    public List<string> Events { get; init; }=[];
    public string Export()
    {
        lock (Events)
            return string.Join(Environment.NewLine,
                "RexApps installation report", AppName+"  |  "+Outcome,
                "Started (UTC)  "+Started.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss"),
                "Last stage  "+Stage, EnvironmentInfo, "",
                "Elapsed (ms)  |  Event", string.Join(Environment.NewLine,Events));
    }
    public void WriteText(string path)
    {
        if (!path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase))
            throw new UserError("Choose a .txt file for the report.");
        File.WriteAllText(path,Export(),new UTF8Encoding(true));
    }
}

internal sealed class InstallHistory
{
    readonly string file;
    public List<InstallReport> Recent { get; }
    public bool Saved { get; private set; }=true;

    public InstallHistory(string folder)
    {
        file=Path.Combine(folder,"install-reports.json");
        Recent=[];
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length>512*1024) return;
            var items=JsonSerializer.Deserialize<List<InstallReport>>(File.ReadAllBytes(file));
            if (items!=null) Recent.AddRange(items.Where(r=>r is {Events:not null,AppName:not null}).Take(10));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
    }

    internal void Save()
    {
        try { Locations.Save(file,JsonSerializer.SerializeToUtf8Bytes(Recent)); Saved=true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Saved=false; }
    }

    public InstallLog Begin(Product p,Installed? current,Release? target,bool componentOnly=false)
    {
        var report=new InstallReport(p.Name,DateTimeOffset.UtcNow,
            $"RexApps {App.Version}  |  Windows {Environment.OSVersion.Version}  |  {RuntimeInformation.OSArchitecture}  |  process {RuntimeInformation.ProcessArchitecture}");
        Recent.Insert(0,report);
        if (Recent.Count>10) Recent.RemoveAt(10);
        var log=new InstallLog(this,report);
        log.Step(componentOnly?"Prerequisite setup":current==null?"New installation":"Update");
        if (!componentOnly) log.Detected("Before",current);
        if (target!=null)
            log.Note($"Target {InstallLog.VersionLabel(target.Version)}  |  Expected bytes {target.Size}");
        log.FreeSpace();
        return log;
    }
}

internal sealed class InstallLog(InstallHistory history,InstallReport report)
{
    readonly Stopwatch timer=Stopwatch.StartNew();
    public InstallReport Report=>report;
    public static string VersionLabel(string? raw) =>
        raw!=null && Regex.IsMatch(raw,@"\A[0-9]{1,9}(?:\.[0-9]{1,9}){0,4}(?:[a-z]|-(?:beta|rc|alpha|preview)\.[0-9]{1,6})?\z")
            ? raw : "unknown";

    public void Note(string text)
    {
        lock (report.Events) report.Events.Add($"{timer.ElapsedMilliseconds,9}  |  {text}");
        history.Save();
    }
    public void Step(string name)
    {
        report.Stage=name;
        Note(name);
    }
    public void Detected(string label,Installed? found)
    {
        Note(label+"  |  "+(found==null?"No installation detected":
            $"Version {VersionLabel(found.Version)}  |  Executable located {found.Path.Length>0}"));
        if (report.AppName!="RexNotes") return;
        // A partial NSIS install may have copied files without completing registration.
        // Inspect only presence, never read the user's notes or report the selected path.
        try
        {
            var standard=Path.Combine(Locations.Programs,"RexNotes");
            var folder=found is {Path.Length:>0} && Path.IsPathFullyQualified(found.Path)
                ? Path.GetDirectoryName(found.Path)??standard : standard;
            if (folder.StartsWith(@"\\")) return;
            var kind=folder.Equals(standard,StringComparison.OrdinalIgnoreCase)?"default":"detected";
            bool Exists(string relative)=>File.Exists(Path.Combine(folder,relative));
            Note($"RexNotes files ({kind} folder)  |  EXE {Exists("RexNotes.exe")}  |  App package {Exists(@"resources\app.asar")}  |  Uninstaller {Exists("Uninstall RexNotes.exe")}");
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        { Note("Could not inspect application files"); }
    }
    public void FreeSpace()
    {
        try
        {
            var disk=new DriveInfo(Path.GetPathRoot(Locations.Data)!);
            Note($"Free on download drive {disk.AvailableFreeSpace/1048576} MiB");
        }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {Note("Free space unavailable");}
    }
    public void ExitCode(int code,TimeSpan elapsed) =>
        Note($"Setup exit {code} (0x{code:X8})  |  Duration {(long)elapsed.TotalMilliseconds} ms");
    public void Finish(string outcome)
    {
        report.Outcome=outcome;
        Note(outcome);
    }
    public void Failed(Exception ex)
    {
        // Only record known error categories and numeric codes. UserError is also
        // filtered because its text could include input from future integrations.
        var error=ex switch {
            Win32Exception win=>$"Windows error {win.NativeErrorCode}",
            UnauthorizedAccessException=>"Access denied",
            IOException=>"File operation failed",
            System.Net.Http.HttpRequestException http=>"Network error "+http.HttpRequestError,
            CryptographicException=>"Protected key unavailable",
            UserError u when u.Message.StartsWith("Checksum mismatch")=>"Checksum mismatch",
            UserError u when u.Message.StartsWith("Key rejected")=>"Key rejected",
            UserError u when u.Message.StartsWith("Incomplete download")=>"Incomplete download",
            UserError u when u.Message.StartsWith("There isn’t enough space")=>"Insufficient disk space",
            UserError u when u.Message.StartsWith("Close ")=>"Application running",
            UserError u when u.Message.StartsWith("Your installation changed")=>"Installation changed",
            UserError u when u.Message.StartsWith("Setup ended")=>"Installed version unconfirmed",
            UserError u when u.Message.StartsWith("Setup stopped")=>"Installer returned an error",
            UserError u when u.Message.StartsWith("Publisher unavailable")=>"Publisher unavailable",
            UserError=>"Check failed",
            _=>"Unexpected error"
        };
        Note($"{error}  |  {ex.GetType().Name}  |  HRESULT 0x{ex.HResult:X8}");
        Finish("Failed");
    }
}

internal sealed partial class Shell
{
    readonly InstallHistory reports;
    static void ExportReport(Window owner,InstallReport report)
    {
        var dialog=new SaveFileDialog {
            Title="Export installation report",Filter="Text report (*.txt)|*.txt",DefaultExt=".txt",
            FileName=$"RexApps-{report.AppName.Replace(" ","")}-{report.Started.LocalDateTime:yyyyMMdd-HHmmss}.txt"
        };
        try
        {
            if (dialog.ShowDialog(owner)!=true) return;
            report.WriteText(dialog.FileName);
            Prompt.Notice(owner,"Report exported","The text file is ready to share. Nothing was uploaded.");
        }
        catch(Exception ex) {Prompt.Notice(owner,"Couldn’t export report",Feeds.Explain(ex));}
    }
    void ShowFailure(InstallLog log,Exception ex)
    {
        log.Failed(ex);
        var report=log.Report;
        var reason=Feeds.Explain(ex);
        Record(report.AppName+"  ·  "+reason);
        var text=reason+"\n\nStage  ·  "+report.Stage+"\n\n"+
            (reports.Saved?"Report saved automatically. You can export it later from Activity.":"Local storage unavailable. Export this report before closing RexApps.");
        var popup=new Prompt(this,report.AppName+" setup stopped",text);
        popup.Action("Export report",()=>ExportReport(popup,report));
        popup.Action("Close",popup.Accept,true);
        popup.ShowDialog();
    }
    void ReportRows()
    {
        content.Children.Add(Label("Installation reports",17,"Text",true).Pad(bottom:5));
        var note=reports.Recent.Count==0?"Installation reports are saved automatically on this PC.":
            reports.Saved?"The last 10 attempts are saved automatically on this PC.":"Reports are in memory only. Export a copy before closing.";
        content.Children.Add(Label(note+" No keys or personal paths are included.",13,"Muted").Pad(bottom:14,right:12));
        foreach (var report in reports.Recent)
        {
            var copy=Btn("Copy",()=>{
                try { Clipboard.SetText(report.Export()); sub.Text="Installation report copied"; }
                catch {sub.Text="Clipboard busy. Try again.";}
            },"Clear");
            AutomationProperties.SetName(copy,"Copy "+report.AppName+" report");
            var export=Btn("Export report",()=>ExportReport(this,report),"Selected","Action");
            AutomationProperties.SetName(export,"Export "+report.AppName+" report");
            Line(report.AppName+"   ·   "+report.Outcome,
                $"{report.Started.LocalDateTime:MMM d, h:mm:ss tt}   ·   {report.Stage}",Row(copy.Pad(right:5),export));
        }
        content.Children.Add(Label("Recent activity",17,"Text",true).Pad(top:8,bottom:12));
    }
}

using SharpCompress.Archives;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace RexApps;

internal static class Installer
{
    static readonly HashSet<string> Keep = new(StringComparer.OrdinalIgnoreCase)
        { "User","data","portable.txt","settings.json","rexyts.db","rexyts.log","posters","rexapps-version.txt" };

    internal static string Under(string root,string relative)
    {
        var parts=relative.Replace('/','\\').Split('\\');
        if (parts.Any(x=>x is "" or "." or ".." || x.EndsWith('.') || x.EndsWith(' ') ||
                x.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || x.EndsWith(".key",StringComparison.OrdinalIgnoreCase)))
            throw new UserError("This package contains an unsafe file name.");
        string current=Path.GetFullPath(root);
        foreach (var part in parts)
        {
            current=Path.Combine(current,part);
            if ((File.Exists(current) || Directory.Exists(current)) && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new UserError("A linked file or folder blocks this update.");
        }
        return current;
    }

    internal static string Extract(string file,string output,Product app,CancellationToken ct)
    {
        Directory.CreateDirectory(output);
        long total=0;
        using var archive=ArchiveFactory.OpenArchive(file);
        int files=0;
        // A solid 7z archive must be decompressed once in entry order.
        var block=new byte[81920];
        if (app.Id=="dolphin")
        {
            using var reader=archive.ExtractAllEntries();
            while (reader.MoveToNextEntry()) Write(reader.Entry,()=>reader.OpenEntryStream());
        }
        else foreach (var entry in archive.Entries) Write(entry,()=>entry.OpenEntryStream());
        void Write(SharpCompress.Common.IEntry entry,Func<Stream> open)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.IsDirectory) return;
            if (entry.IsEncrypted || !string.IsNullOrEmpty(entry.LinkTarget) || ++files>40000)
                throw new UserError("Unsupported archive contents.");
            string path=Under(output,entry.Key ?? "");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var read=open();
            using var write=new FileStream(path,FileMode.CreateNew);
            int n;
            while ((n=read.Read(block))>0)
            {
                ct.ThrowIfCancellationRequested();
                total+=n;
                if (total>6L*1024*1024*1024) throw new UserError("Archive exceeds the unpacked size limit.");
                write.Write(block,0,n);
            }
        }
        var matches=Directory.GetFiles(output,app.Exe,SearchOption.AllDirectories);
        if (matches.Length!=1) throw new UserError("The expected program wasn’t found in the package.");
        return Path.GetDirectoryName(matches[0])!;
    }

    internal static void ValidateYts(string root,string source,string version)
    {
        var exe=Path.Combine(root,"RexYTS.exe");
        var runtime=Path.Combine(root,"_internal");
        if (source!=root || !File.Exists(exe) || !Directory.Exists(runtime) ||
            !Directory.EnumerateFiles(runtime,"python3*.dll").Any(f=>Regex.IsMatch(Path.GetFileName(f),@"^python3\d+\.dll$",RegexOptions.IgnoreCase)) ||
            !File.Exists(Path.Combine(runtime,@"PySide6\Qt6Core.dll")) ||
            !File.Exists(Path.Combine(runtime,@"PySide6\Qt6Widgets.dll")) ||
            !File.Exists(Path.Combine(runtime,@"PySide6\plugins\platforms\qwindows.dll")))
            throw new UserError("The Windows package is missing RexYTS or its bundled Python and Qt files. No files were installed.");
        var marker=Path.Combine(root,"rexapps-version.txt");
        bool legacy=version=="0.2.0";
        if ((!legacy && !File.Exists(marker)) || (File.Exists(marker) && File.ReadAllText(marker).Trim()!=version)
            || (!legacy && FileVersionInfo.GetVersionInfo(exe).ProductVersion!=version))
            throw new UserError("The RexYTS package version doesn’t match the release. Refresh and try again.");
    }

    internal static void Apply(string source,string dir,string version,bool replaceYtsRuntime=false)
    {
        Directory.CreateDirectory(dir);
        if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))
            throw new UserError("Choose a local installation folder without links.");
        var files=Directory.GetFiles(source,"*",SearchOption.AllDirectories)
            .Select(f=>Path.GetRelativePath(source,f)).Where(f=>!Keep.Contains(f.Split('\\')[0])).ToList();
        if (replaceYtsRuntime)
            files.RemoveAll(f=>f.StartsWith(@"_internal\",StringComparison.OrdinalIgnoreCase));
        File.WriteAllText(Path.Combine(source,"rexapps-version.txt"),version);
        files.Add("rexapps-version.txt");
        var backup=Path.Combine(dir,".rexapps-backup");
        if (Directory.Exists(backup)) throw new UserError("An interrupted update needs review. Open the app folder and check .rexapps-backup.");
        var changed=new Stack<(string target,string? old)>();
        string runtime=Path.Combine(dir,"_internal"), previous=Path.Combine(backup,"old-runtime");
        bool swapped=false;
        Directory.CreateDirectory(backup);
        try
        {
            File.WriteAllLines(Path.Combine(backup,"pending.txt"),files);
            if (replaceYtsRuntime)
            {
                // Replace the entire private PyInstaller runtime to avoid loading stale DLLs.
                Under(dir,"_internal");
                if (Directory.Exists(runtime) && (!File.Exists(Path.Combine(dir,"RexYTS.exe")) ||
                    !Directory.EnumerateFiles(runtime,"python3*.dll").Any()))
                    throw new UserError("An unrelated _internal folder is in the way. Check the RexYTS folder before continuing.");
                var nextRuntime=Path.Combine(backup,"new-runtime");
                string bundled=Path.Combine(source,"_internal");
                foreach (string file in Directory.EnumerateFiles(bundled,"*",SearchOption.AllDirectories))
                {
                    string dest=Under(nextRuntime,Path.GetRelativePath(bundled,file));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(file,dest);
                }
                if (Directory.Exists(runtime)) Directory.Move(runtime,previous);
                Directory.Move(nextRuntime,runtime);
                swapped=true;
            }
            foreach (var relative in files)
            {
                var to=Under(dir,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                var from=Path.Combine(source,relative);
                var next=Path.Combine(backup,"next");
                File.Copy(from,next);
                string? old=null;
                if (File.Exists(to))
                {
                    old=Path.Combine(backup,"previous",relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(old)!);
                    File.Replace(next,to,old);
                }
                else File.Move(next,to);
                changed.Push((to,old));
            }
        }
        catch
        {
            try
            {
                while (changed.TryPop(out var change))
                    if (change.old==null) File.Delete(change.target);
                    else File.Move(change.old,change.target,true);
                if (swapped) Directory.Move(runtime,Path.Combine(backup,"new-runtime"));
                if (Directory.Exists(previous)) Directory.Move(previous,runtime);
            }
            catch
            {
                throw new UserError("Recovery is incomplete. Your previous files are in .rexapps-backup in the app folder.");
            }
            Clean(backup);
            throw;
        }
        Clean(backup);
    }

    public static void Clean(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir,true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void CheckClosed(Product p,Installed? local)
    {
        if (local == null) return;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(p.Exe)))
        {
            using (process)
            try
            {
                if (local.Path=="" || string.Equals(process.MainModule?.FileName,local.Path,StringComparison.OrdinalIgnoreCase))
                    throw new UserError($"Close {p.Name} first, including its tray icon, then try again.");
            }
            catch (InvalidOperationException) { }
        }
    }

    public static void Shortcut(Product app,string exe)
    {
        var folder=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        var path=Path.Combine(folder,app.Name+".lnk");
        if (File.Exists(path)) return;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic shortcut=shell.CreateShortcut(path);
        shortcut.TargetPath=exe;
        shortcut.WorkingDirectory=Path.GetDirectoryName(exe)!;
        shortcut.Save();
    }

    // Use Windows Authenticode policy for executables without a feed digest and for the hub itself.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct TrustFile
    {
        public uint Size;
        [MarshalAs(UnmanagedType.LPWStr)] public string Path;
        public IntPtr Handle,KnownSubject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public IntPtr Callback,Client;
        public uint UI,Revocation,Choice;
        public IntPtr File;
        public uint State;
        public IntPtr StateData,Url;
        public uint Flags,Context;
        public IntPtr Settings;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref TrustData data);
    static string Signer(string file)
    {
        var action=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var info=new TrustFile {Size=(uint)Marshal.SizeOf<TrustFile>(),Path=file};
        var ptr=Marshal.AllocHGlobal((int)info.Size);
        Marshal.StructureToPtr(info,ptr,false);
        try
        {
            var data=new TrustData { Size=(uint)Marshal.SizeOf<TrustData>(), UI=2, Choice=1, File=ptr, Flags=0x80 };
            if (WinVerifyTrust(new IntPtr(-1),ref action,ref data)!=0)
                throw new UserError("Windows could not verify the installer signature.");
            // The certificate loader expects a certificate file. This is a signed PE.
#pragma warning disable SYSLIB0057
            using var cert=X509Certificate.CreateFromSignedFile(file);
#pragma warning restore SYSLIB0057
            return cert.Subject;
        }
        finally { Marshal.DestroyStructure<TrustFile>(ptr); Marshal.FreeHGlobal(ptr); }
    }

    public static void VerifyPublisher(Product p,string file)
    {
        if (p.Id is not ("surfshark" or "rexapps" or "vc64" or "webview")) return;
        var subject=Signer(file);
        if (p.Id is "vc64" or "webview")
        {
            if (!Regex.IsMatch(subject,@"(?:^|, )CN=Microsoft Corporation(?:,|$)",RegexOptions.IgnoreCase))
                throw new UserError("The runtime installer is not signed by Microsoft.");
            return;
        }
        if (p==Feeds.Hub ? subject!=Signer(Environment.ProcessPath!) :
            !Regex.IsMatch(subject,@"(?:^|, )CN=""?Surfshark\b",RegexOptions.IgnoreCase))
            throw new UserError("Unexpected installer publisher. The update was stopped.");
    }
    public static bool SignedHub()
    {
        try { _=Signer(Environment.ProcessPath!); return true; }
        catch (Exception ex) when (ex is CryptographicException or UserError) { return false; }
    }

    public static async Task<string> RunSetup(Product p,string file,Release release,InstallLog log)
    {
        var start=new ProcessStartInfo(file) {UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)!};
        if (p.Id=="surfshark") start.Verb="runas";
        if (p==Feeds.Hub) start.Arguments="/UPDATE=1 /SILENT /NORESTART";
        log.Step("Launch installer");
        var clock=Stopwatch.StartNew();
        using var process=Process.Start(start) ?? throw new UserError("Setup could not start.");
        if (p==Feeds.Hub) return "Restarting RexApps";
        log.Step("Waiting for installer");
        await process.WaitForExitAsync();
        log.ExitCode(process.ExitCode,clock.Elapsed);
        return await CheckResult(p,release,process.ExitCode,log,()=>Detection.Find(p,""));
    }

    internal static async Task<string> CheckResult(Product p,Release release,int code,InstallLog log,Func<Installed?> detect)
    {
        if (code is 3010 or 1641) return "Restart Windows to finish installation.";
        if (code!=0)
        {
            log.Step("Installer returned an error");
            try { log.Detected("After exit",await Task.Run(detect)); }
            catch(Exception) {log.Note("Could not check installation after exit");}
            log.FreeSpace();
            throw new UserError($"Setup stopped with code {code}. If the installer showed its own message, include it when sharing the report.");
        }
        log.Step("Confirm installed version");
        for (var attempt=1;attempt<=3;attempt++)
        {
            if(attempt>1) await Task.Delay(1000);
            var after=await Task.Run(detect);
            log.Detected("Check "+attempt,after);
            if (after!=null && (p.SelfManaged || after.Version!="" && Entry.Compare(after.Version,release.Version,p.Id)>=0)
                && !(p.Id is "rexmessages" or "rexdesk" && after.Edition is "Public" or "Unknown"))
                return p.Name+" installed";
        }
        throw new UserError("Setup ended, but RexApps couldn’t confirm the new version. Check the Start menu and refresh before trying again.");
    }
}

namespace RexApps;

internal static class Detection
{
    const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    static readonly string[] LinkRoots = [Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)];
    static bool SameName(string path, Product p) =>
        Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") && File.Exists(path) &&
        Path.GetFileName(path).Equals(p.Exe, StringComparison.OrdinalIgnoreCase);

    static (string path, string version)? RegistryEntry(Product p)
    {
        foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Registry64),
                 (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var entries = root.OpenSubKey(Uninstall);
            if (entries == null) continue;
            foreach (var id in entries.GetSubKeyNames())
            {
                try
                {
                    using var key = entries.OpenSubKey(id);
                    string Value(string k) => (key?.GetValue(k) as string ?? "").Trim().Trim('"');
                    var title = Value("DisplayName");
                    var pattern = @"^" + Regex.Escape(p.Name).Replace(@"\ ", @"\s*") + @"(?:\s+(?:Friends|Personal))?(?:\s+v?\d\S*)?(?:\s+\(x64\))?$";
                    if (!Regex.IsMatch(title, pattern, RegexOptions.IgnoreCase)) continue;
                    var icon = Regex.Replace(Value("DisplayIcon"), @",\s*-?\d+$", "").Trim('"');
                    var exe = Path.Combine(Value("InstallLocation"), p.Exe);
                    return (SameName(icon,p) ? icon : SameName(exe,p) ? exe : "", Value("DisplayVersion"));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
            }
        }
        return null;
    }

    static string FindOther(Product p)
    {
        foreach (string folder in new[] {p.DefaultDir, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                  Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)})
        {
            var path = folder == p.DefaultDir ? Path.Combine(folder,p.Exe) :
                Path.Combine(folder, p.Id == "brave" ? @"BraveSoftware\Brave-Browser\Application" : p.Folder, p.Exe);
            if (SameName(path,p)) return path;
        }
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(p.Exe)))
        {
            using (process)
            try
            {
                var path = process.MainModule?.FileName ?? "";
                if (SameName(path,p)) return path;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        }
        foreach (var dir in LinkRoots.Where(Directory.Exists))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = dir != LinkRoots[2],
                MaxRecursionDepth = 4, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var link in Directory.EnumerateFiles(dir, "*.lnk", options))
            {
                var stem = Path.GetFileNameWithoutExtension(link).Replace(" ","");
                if (!stem.Equals(p.Name.Replace(" ",""),StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                    string path = shell.CreateShortcut(link).TargetPath;
                    if (SameName(path,p)) return path;
                }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException) { }
            }
        }
        return "";
    }

    static string Edition(Product p, string path)
    {
        if (p.Id is not ("rexdesk" or "rexmessages")) return "";
        if (path == "") return "Unknown";
        var resources = Path.Combine(Path.GetDirectoryName(path)!, "resources");
        var source = Path.Combine(resources,"app.asar");
        if (!File.Exists(source))
            source = Path.Combine(resources, p.Id == "rexdesk" ? @"app\package.json" : @"app\out\main\index.js");
        if (!File.Exists(source)) return "Unknown";
        using var stream = File.OpenRead(source);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var buffer = new char[65536];
        string carry = "";
        int count;
        while ((count = reader.Read(buffer)) > 0)
        {
            string part = carry + new string(buffer,0,count);
            if (p.Id == "rexmessages")
            {
                if (part.Contains("notesApiPort")) return "Personal";
            }
            else
            {
                var match = Regex.Match(part, "\"rexdeskEdition\"\\s*:\\s*\"(friends|standard)\"");
                if (match.Success) return match.Groups[1].Value == "friends" ? "Friends" : "Public";
            }
            carry = part[Math.Max(0,part.Length-128)..];
        }
        return p.Id == "rexmessages" ? "Public" : "Unknown";
    }

    internal static string YtsVersion(string path)
    {
        var info=FileVersionInfo.GetVersionInfo(path);
        if (info.ProductName=="RexYTS" && Regex.IsMatch(info.ProductVersion??"", @"^\d+\.\d+\.\d+$"))
            return info.ProductVersion!;
        // Older PyInstaller releases have no product stamp. An old launcher
        // version must never be mistaken for the application version.
        var marker=Path.Combine(Path.GetDirectoryName(path)!,"rexapps-version.txt");
        var value=File.Exists(marker) ? File.ReadLines(marker).FirstOrDefault()?.Trim() : null;
        return value!=null && Regex.IsMatch(value,@"^\d+\.\d+\.\d+$") ? value : "";
    }
    public static Installed? Find(Product p, string dolphin)
    {
        var found = RegistryEntry(p);
        var path = p.Id == "dolphin" && SameName(dolphin,p) ? dolphin : found?.path ?? "";
        if (path == "") path = FindOther(p);
        if (path == "" && found == null) return null;
        if (p.Id=="rexyts" && path!="") return new(path,YtsVersion(path));
        var version = found?.version ?? "";
        if (path.Length > 0)
        {
            var record = Path.Combine(Path.GetDirectoryName(path)!, "rexapps-version.txt");
            if (p.Archive && File.Exists(record)) version = File.ReadLines(record).FirstOrDefault()?.Trim() ?? "";
            if (version == "" || p.Id == "surfshark")
            {
                var details = FileVersionInfo.GetVersionInfo(path);
                var match = Regex.Match(details.ProductVersion ?? details.FileVersion ?? "",
                    p.Id == "dolphin" ? @"\d{4}[a-z]?" : @"\d+(?:\.\d+){1,3}");
                if (match.Success) version = match.Value;
            }
        }
        return new(path,version,Edition(p,path));
    }
}

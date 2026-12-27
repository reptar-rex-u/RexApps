global using System.IO;
global using System.Diagnostics;
global using System.Text;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Security.Cryptography;
global using Microsoft.Win32;

namespace RexApps;

internal record Product(string Id, string Name, string Group, string Description, string Exe,
    string Repo = "", string Pattern = "", string Key = "", string Badge = "", string Color = "#72A7FF")
{
    public bool Archive => Id is "rexhides" or "rexyts" or "rexrain" or "dolphin";
    public bool SelfManaged => Id is "brave" or "surfshark";
    public string Folder => Id == "recomp" ? "RecompLauncher" : Name;
    public string DefaultDir => Path.Combine(Locations.Programs, Folder);
    public static readonly Product[] All =
    [
        new("rexdesk", "RexDesk", "RexApps", "Friends edition", "RexDesk.exe", Key:"friends"),
        new("rexnotes", "RexNotes", "RexApps", "Notes & lists", "RexNotes.exe", Key:"notes"),
        new("rexmessages", "RexMessages", "RexApps", "Personal edition", "RexMessages.exe",
            "reptar-rex-u/RexMessages-Personal", @"^RexMessages-Setup-[\d.]+\.exe$", "messages"),
        new("rexhides", "RexHides", "RexApps", "Desktop privacy", "RexHides.exe",
            "reptar-rex-u/RexHides", @"^RexHides-.+-win-x64\.zip$", Badge:"\uED1A", Color:"#BA9AFF"),
        new("rexyts", "RexYTS", "RexApps", "Movie browser", "RexYTS.exe", "reptar-rex-u/RexYTS", @"^RexYTS-\d+\.\d+\.\d+-win-x64\.zip$"),
        new("rexrain", "RexRain", "RexApps", "Rain on your desktop", "RexRain.exe", "reptar-rex-u/RexRain", @"^RexRain-[\d.]+\.zip$"),
        new("surfshark", "Surfshark", "Recommended", "VPN", "Surfshark.exe", Badge:"\uEA18", Color:"#59DBD3"),
        new("brave", "Brave", "Recommended", "Web browser", "brave.exe",
            "brave/brave-browser", @"^BraveBrowserStandaloneSilentSetup\.exe$", Badge:"\uE774", Color:"#FF9766"),
        new("recomp", "Recomp Launcher", "Gaming", "Includes beta releases", "RecompLauncher.exe",
            "elripalda/RecompLauncher", @"^RecompLauncher_.+_x64-setup\.exe$", Badge:"\uE7FC", Color:"#D3A1FF"),
        new("dolphin", "Dolphin", "Gaming", "Emulator · Beta", "Dolphin.exe", Badge:"\uE7F4", Color:"#5CC9FF")
    ];
}

internal record Installed(string Path, string Version, string Edition = "");
internal record Release(string Version, Uri Url, long Size = 0, string Hash = "");
internal class Entry(Product product)
{
    public Product App { get; } = product;
    public Installed? Local;
    public Release? Remote;
    public bool Missing, Checking;
    public bool? RequirementReady;
    public string Error = "";
    public string KeyStatus = "Not checked";
    public bool Switch => Local?.Edition == "Public" && App.Id is "rexdesk" or "rexmessages";
    public bool Unknown => Local?.Edition == "Unknown";
    public bool Newer => Local != null && Remote != null && Local.Version.Length > 0 &&
        Compare(Remote.Version, Local.Version, App.Id) > 0;
    public bool LegacyYts => App.Id=="rexyts" && Local is {Version:"",Path.Length:>0} && Remote!=null;
    public bool Update => (Newer || LegacyYts) && !App.SelfManaged && !Unknown && !Switch;
    public string? Action => Checking || Remote == null || Unknown ? null :
        Local == null ? "Install" : Switch ? "Switch edition" : Update ? "Update" : null;

    public static int Compare(string a, string b, string id)
    {
        static (int[] Numbers, string Tail) Parts(string raw)
        {
            var match = Regex.Match(raw, @"\d+(?:\.\d+)*");
            return (match.Value.Split('.').Select(n => int.TryParse(n, out var x) ? x : 0).ToArray(),
                raw[(match.Index + match.Length)..].Split('+')[0].ToLowerInvariant());
        }
        var (left, l) = Parts(a);
        var (right, r) = Parts(b);
        if (id == "brave" && left.Length + right.Length == 7)
        {
            left = left.TakeLast(3).ToArray();
            right = right.TakeLast(3).ToArray();
        }
        for (int i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            int diff = left.ElementAtOrDefault(i).CompareTo(right.ElementAtOrDefault(i));
            if (diff != 0) return diff;
        }
        if (id != "dolphin" && (l.Length == 0 || r.Length == 0)) return (r.Length > 0).CompareTo(l.Length > 0);
        static string Natural(string t) => Regex.Replace(t, @"\d+", m => m.Value.PadLeft(10,'0'));
        return string.CompareOrdinal(Natural(l), Natural(r));
    }
}

internal static class Locations
{
    public static readonly string Programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
    public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RexApps");
    public static readonly string Legacy = LegacyFolder();
    static string LegacyFolder()
    {
        // Only consider a registered 1.x installation, never a standalone download folder.
        const string uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7C4E2B1-9D58-4F30-8A16-2E9B7C4D5F01}_is1";
        using var key=Registry.CurrentUser.OpenSubKey(uninstall);
        var path=key?.GetValue("InstallLocation") as string;
        return path!=null && Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\")
            ? path : Path.Combine(Programs,"RexApps");
    }
    public static readonly string Cache = Path.Combine(Data, "Downloads");
    public static void Save(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".new";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, true);
    }
}

internal sealed class Vault(string directory)
{
    string FileFor(Product p) => p.Key is "friends" or "notes" or "messages"
        ? Path.Combine(directory, p.Key + ".bin") : throw new ArgumentException();
    public bool Has(Product p) => File.Exists(FileFor(p));
    public void Remove(Product p) => File.Delete(FileFor(p));
    static byte[] Context(Product p) => Encoding.UTF8.GetBytes("RexApps/" + p.Key);
    public static string Parse(string text)
    {
        text = text.Trim();
        if (text.Length is 0 or > 4096 || text.Any(c => c < 33 || c > 126))
            throw new UserError("Enter a single key without spaces or line breaks.");
        return text;
    }
    public static string FromFile(string path)
    {
        if (new FileInfo(path).Length > 8192) throw new UserError("Choose a small text file containing one key.");
        return Parse(File.ReadAllText(path));
    }
    public void Put(Product p, string text)
    {
        var plain = Encoding.UTF8.GetBytes(Parse(text));
        try
        {
            var encrypted = ProtectedData.Protect(plain, Context(p), DataProtectionScope.CurrentUser);
            var check = ProtectedData.Unprotect(encrypted, Context(p), DataProtectionScope.CurrentUser);
            try { if (!plain.SequenceEqual(check)) throw new CryptographicException(); }
            finally { CryptographicOperations.ZeroMemory(check); }
            Locations.Save(FileFor(p), encrypted);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    public string Get(Product p)
    {
        if (p.Key == "" || !Has(p)) return "";
        var plain = ProtectedData.Unprotect(File.ReadAllBytes(FileFor(p)), Context(p), DataProtectionScope.CurrentUser);
        try { return Parse(Encoding.UTF8.GetString(plain)); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}

internal class UserError(string message) : Exception(message);
internal class Preferences
{
    public string Dolphin { get; set; } = "";
    public string Filter { get; set; } = "All apps";
    public double Width { get; set; } = 1130;
    public double Height { get; set; } = 830;
    public bool CheckOnLaunch { get; set; } = true;
    public Dictionary<string, Snapshot> Last { get; set; } = [];
    public List<string> History { get; set; } = [];
    static string FileName => Path.Combine(Locations.Data, "settings.json");
    public static Preferences Read()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(FileName)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }
    public void Save() => Locations.Save(FileName, JsonSerializer.SerializeToUtf8Bytes(this));
}
internal record Snapshot(string Version, DateTime Checked);

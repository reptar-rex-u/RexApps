using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using YamlDotNet.RepresentationModel;

namespace RexApps;

internal static class Feeds
{
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = Timeout.InfiniteTimeSpan };
    public static readonly Product Hub = new("rexapps", "RexApps", "", "", "RexApps.exe",
        "reptar-rex-u/RexApps", @"^RexApps-Setup-\d+\.\d+\.\d+\.exe$");
    public static readonly Product Standalone = Hub with { Pattern=@"^RexApps\.exe$" };

    static string Host(Product p) => p.Id switch {
        "rexdesk" => "rexdesk-updates.reptarrexu.workers.dev",
        "rexnotes" => "rexnotes-updates.reptarrexu.workers.dev",
        "surfshark" => "downloads.surfshark.com",
        "dolphin" => "dolphin-emu.org",
        "vc64" => "aka.ms",
        "webview" => "go.microsoft.com",
        _ => "api.github.com"
    };
    internal static bool Allowed(Product p, Uri url)
    {
        if (!url.IsAbsoluteUri || url.Scheme != "https" || !url.IsDefaultPort || url.UserInfo != "") return false;
        var host = url.IdnHost.ToLowerInvariant();
        if (host == Host(p)) return true;
        if (p.Id=="vc64") return host=="download.visualstudio.microsoft.com";
        if (p.Id=="webview") return host is "msedge.sf.dl.delivery.mp.microsoft.com" or "msedge.b.tlu.dl.delivery.mp.microsoft.com" or "msedge.f.tlu.dl.delivery.mp.microsoft.com" or "msedge.api.cdp.microsoft.com" or "download.microsoft.com";
        if (p.Id == "surfshark") return host.EndsWith(".surfshark.com",StringComparison.Ordinal);
        if (p.Id == "dolphin") return host == "dl.dolphin-emu.org";
        return p.Repo != "" && host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com";
    }

    static async Task<HttpResponseMessage> Request(Product p, Uri url, string key, bool binary, CancellationToken ct,InstallLog? log=null)
    {
        for (var hop=0; hop<7; hop++)
        {
            if (!Allowed(p,url)) throw new UserError("The download address was unexpected. Check the publisher’s release.");
            using var req = new HttpRequestMessage(HttpMethod.Get,url);
            req.Headers.UserAgent.ParseAdd("RexApps/"+App.Version);
            if (url.Host=="api.github.com")
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(binary ? "application/octet-stream" : "application/vnd.github+json"));
            if (key.Length>0 && hop==0 && url.Host==Host(p))
            {
                if (p.Id == "rexmessages") req.Headers.Authorization = new("Bearer",key);
                else if (p.Id is "rexdesk" or "rexnotes") req.Headers.Add("x-"+p.Id+"-key",key);
            }
            var res = await Client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            log?.Note($"HTTP {(int)res.StatusCode}  |  Request {hop+1}");
            if (res.IsSuccessStatusCode) return res;
            using (res)
            {
                if ((int)res.StatusCode is >=300 and <400 && res.Headers.Location is Uri dest)
                {
                    url = new Uri(url,dest);
                    continue;
                }
                if (res.StatusCode == HttpStatusCode.TooManyRequests ||
                    res.Headers.TryGetValues("X-RateLimit-Remaining",out var remaining) && remaining.Contains("0"))
                    throw new UserError("Request limit reached. Try again later.");
                if (res.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized && key.Length>0)
                    throw new UserError("Key rejected. Check access or replace the key.");
                if (res.StatusCode == HttpStatusCode.NotFound && key.Length>0)
                    throw new UserError("No accessible release. Check key permissions.");
                throw new UserError($"Publisher unavailable (HTTP {(int)res.StatusCode}). Try again later.");
            }
        }
        throw new UserError("Too many redirects. Check the publisher’s release.");
    }

    static async Task<byte[]> Metadata(Product p,string path,string key,CancellationToken ct)
    {
        using var response=await Request(p,new Uri("https://"+Host(p)+path),key,false,ct);
        await response.Content.LoadIntoBufferAsync(5*1024*1024,ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    internal static Release Yaml(Product p, Uri feed, string text)
    {
        var yaml = new YamlStream();
        yaml.Load(new StringReader(text));
        var map=(YamlMappingNode)yaml.Documents[0].RootNode;
        string Field(string field) => ((YamlScalarNode)map.Children[field]).Value ?? "";
        var version=Field("version");
        var name=Field("path");
        var prefix=p.Id=="rexdesk" ? "RexDesk-Friends-Setup-" : "RexNotes-Setup-";
        var hash=Field("sha512");
        if (!Regex.IsMatch(version,@"^\d+(\.\d+)+$") || name != prefix+version+".exe" || Convert.FromBase64String(hash).Length!=64)
            throw new UserError("The private installer details could not be verified.");
        long size=0;
        if (map.Children.TryGetValue("files",out var files) && files is YamlSequenceNode list)
            foreach (var row in list.OfType<YamlMappingNode>())
                if (row.Children.TryGetValue("url",out var file) && file.ToString()==name &&
                    row.Children.TryGetValue("size",out var length)) long.TryParse(length.ToString(),out size);
        return new(version,new Uri(feed,name),size,"sha512:"+hash);
    }

    internal static Release GitHub(Product p,JsonElement root)
    {
        var releases = root.ValueKind==JsonValueKind.Array ? root.EnumerateArray().ToArray() : new[] {root};
        foreach (var rel in releases)
        {
            if (rel.GetProperty("draft").GetBoolean()) continue;
            if (p.Id==Hub.Id && rel.TryGetProperty("prerelease",out var pre) && pre.GetBoolean()) continue;
            var version=(rel.GetProperty("tag_name").GetString() ?? "").TrimStart('v');
            if (p.Id==Hub.Id && !Regex.IsMatch(version,@"^\d+\.\d+\.\d+$")) continue;
            if (!Regex.IsMatch(version,@"^\d[\w.+-]{0,63}$")) continue;
            foreach (var asset in rel.GetProperty("assets").EnumerateArray())
            {
                var name=asset.GetProperty("name").GetString()!;
                if (!Regex.IsMatch(name,p.Pattern,RegexOptions.IgnoreCase) ||
                    name.Contains("source",StringComparison.OrdinalIgnoreCase)) continue;
                if (p==Hub && name!="RexApps-Setup-"+version+".exe") continue;
                if (p==Standalone && name!="RexApps.exe") continue;
                if (p.Id=="rexyts" && name!="RexYTS-"+version+"-win-x64.zip") continue;
                var hash=asset.TryGetProperty("digest",out var digest) ? digest.GetString() ?? "" : "";
                var url = new Uri(asset.GetProperty("url").GetString()!);
                if (url.Host!="api.github.com" || !url.AbsolutePath.StartsWith("/repos/"+p.Repo+"/releases/assets/",StringComparison.OrdinalIgnoreCase))
                    throw new UserError("Unexpected release address.");
                if (!Regex.IsMatch(hash,@"^sha256:[a-fA-F0-9]{64}$"))
                    throw new UserError("No checksum available for this build.");
                return new(version,url,asset.GetProperty("size").GetInt64(),hash);
            }
        }
        throw new UserError("No compatible Windows release found.");
    }

    public static async Task<Release> Check(Product p,string key,CancellationToken ct)
    {
        if (p.Id is "rexdesk" or "rexnotes")
        {
            var path=p.Id=="rexdesk" ? "/win-friends/latest.yml" : "/win/latest.yml";
            var data=await Metadata(p,path,key,ct);
            return Yaml(p,new Uri("https://"+Host(p)+path), Encoding.UTF8.GetString(data));
        }
        if (p.Id=="surfshark")
        {
            var data=await Metadata(p,"/windows/stable64/meta/windows-changelog.txt","",ct);
            var version=Regex.Match(Encoding.Unicode.GetString(data),@"Surfshark\s+([\d.]+)").Groups[1].Value;
            if (version=="") version=Regex.Match(Encoding.UTF8.GetString(data),@"Surfshark\s+([\d.]+)").Groups[1].Value;
            return new(version,new Uri("https://downloads.surfshark.com/windows/latest/SurfsharkSetup.exe"));
        }
        if (p.Id=="dolphin")
        {
            using var info=JsonDocument.Parse(await Metadata(p,"/update/latest/beta/","",ct));
            var asset=info.RootElement.GetProperty("artifacts").EnumerateArray().First(a=>a.GetProperty("system").GetString()=="Windows x64");
            var url=new Uri(asset.GetProperty("url").GetString()!);
            var version=info.RootElement.GetProperty("shortrev").ToString();
            if (!Allowed(p,url) || !url.AbsolutePath.EndsWith(".7z") || !Regex.IsMatch(version,@"^\d+[a-z]?$"))
                throw new UserError("Unexpected Dolphin package.");
            return new(version,url);
        }
        string selector = p.Id=="recomp" ? "?per_page=12" : "/latest";
        using var json=JsonDocument.Parse(await Metadata(p,"/repos/"+p.Repo+"/releases"+selector,key,ct));
        return GitHub(p,json.RootElement);
    }

    internal static void Validate(Release release,byte[] bytes)
    {
        if (release.Hash=="") return;
        var expected=release.Hash.StartsWith("sha512:") ? Convert.FromBase64String(release.Hash[7..]) : Convert.FromHexString(release.Hash[7..]);
        if (!expected.SequenceEqual(bytes)) throw new UserError("Checksum mismatch. The download was discarded.");
    }

    public static async Task Download(Product p,Release release,string key,string file,IProgress<double> progress,CancellationToken ct,InstallLog? log=null)
    {
        using var res=await Request(p,release.Url,key,true,ct,log);
        long expected=release.Size>0 ? release.Size : res.Content.Headers.ContentLength ?? 0;
        if (expected>0 && new DriveInfo(Path.GetPathRoot(file)!).AvailableFreeSpace < expected+10*1024*1024)
            throw new UserError("There isn’t enough space for this download.");
        using var hash=IncrementalHash.CreateHash(release.Hash.StartsWith("sha512:") ? HashAlgorithmName.SHA512 : HashAlgorithmName.SHA256);
        await using var input=await res.Content.ReadAsStreamAsync(ct);
        await using var output=new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None,131072,true);
        byte[] buffer=new byte[131072];
        long total=0;
        int n;
        long last=0;
        while ((n=await input.ReadAsync(buffer,ct))>0)
        {
            hash.AppendData(buffer,0,n);
            await output.WriteAsync(buffer.AsMemory(0,n),ct);
            total+=n;
            if (total>4L*1024*1024*1024 || expected>0 && total>expected) throw new UserError("Unexpected package size.");
            if (Environment.TickCount64-last>=90)
            {
                progress.Report(expected>0 ? (double)total/expected : -1);
                last=Environment.TickCount64;
            }
        }
        log?.Step("Verify download");
        log?.Note($"Received {total} bytes  |  Expected {expected}");
        if (total==0 || expected>0 && total!=expected) throw new UserError("Incomplete download. Please retry.");
        Validate(release,hash.GetHashAndReset());
        log?.Note(release.Hash==""?"No feed checksum":release.Hash.StartsWith("sha512:")?"SHA-512 matched":"SHA-256 matched");
    }

    public static string Explain(Exception error) => error switch {
        UserError e => e.Message,
        OperationCanceledException => "The request timed out. Try again.",
        HttpRequestException => "Couldn’t connect. Check your internet connection.",
        CryptographicException => "Couldn’t unlock the saved key. Import it again.",
        UnauthorizedAccessException => "Access denied. Check folder permissions.",
        IOException => "File unavailable. Check free space and close any open files.",
        System.ComponentModel.Win32Exception { NativeErrorCode: 1223 } => "Permission request canceled.",
        _ => "Unable to complete this action. Refresh and try again."
    };
}

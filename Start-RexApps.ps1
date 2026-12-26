# RexApps local app. Windows PowerShell 5.1, no Node, no existing Rex apps.
# Listens on 127.0.0.1 only. The Friends feed key stays in friends.key and is never written to a response.
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Web = Join-Path $Root "web"
$KeyFile = Join-Path $Root "friends.key"
$Port = 18770
$HubVersion = "1.2.0"
$FeedUrl = "https://rexdesk-updates.reptarrexu.workers.dev/win-friends/latest.yml"
$FeedBase = "https://rexdesk-updates.reptarrexu.workers.dev/win-friends/"

$State = [hashtable]::Synchronized(@{
  phase = "idle"
  percent = 0
  message = ""
  version = ""
  file = ""
  sha512 = ""
  size = [int64]0
  feedError = ""
  feedAt = [datetime]::MinValue
})
$script:InstallCache = @{ Known = $false; At = [datetime]::MinValue; Value = $null }
$script:EditionCache = @{ Path = ""; Write = [int64]0; Edition = "unknown" }

function Get-FriendsKey {
  if (-not (Test-Path -LiteralPath $KeyFile)) { return "" }
  $line = Get-Content -LiteralPath $KeyFile -TotalCount 1
  return ([string]$line).Trim()
}

function Compare-Version([string]$Left, [string]$Right) {
  $a = @([regex]::Matches([string]$Left, "\d+") | ForEach-Object { [int]$_.Value })
  $b = @([regex]::Matches([string]$Right, "\d+") | ForEach-Object { [int]$_.Value })
  $len = [Math]::Max($a.Count, $b.Count)
  for ($i = 0; $i -lt $len; $i++) {
    $av = if ($i -lt $a.Count) { [int]$a[$i] } else { 0 }
    $bv = if ($i -lt $b.Count) { [int]$b[$i] } else { 0 }
    if ($av -ne $bv) { return $av - $bv }
  }
  return 0
}

function Get-RexDeskEdition([string]$Asar) {
  if (-not $script:EditionCache) { $script:EditionCache = @{ Path = ""; Write = [int64]0; Edition = "unknown" } }
  if (-not (Test-Path -LiteralPath $Asar)) { return "unknown" }
  $item = Get-Item -LiteralPath $Asar
  $write = $item.LastWriteTimeUtc.Ticks
  if ($script:EditionCache.Path -eq $Asar -and $script:EditionCache.Write -eq $write) {
    return $script:EditionCache.Edition
  }
  $text = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($Asar))
  $edition = "unknown"
  if ($text.Contains('"rexdeskEdition": "friends"') -or $text.Contains('"rexdeskEdition":"friends"')) {
    $edition = "friends"
  } elseif ($text.Contains('"rexdeskEdition": "standard"') -or $text.Contains('"rexdeskEdition":"standard"')) {
    $edition = "standard"
  }
  $script:EditionCache.Path = $Asar
  $script:EditionCache.Write = $write
  $script:EditionCache.Edition = $edition
  return $edition
}

function Find-RexDeskUninstall([string]$Hive) {
  if (-not (Test-Path -LiteralPath $Hive)) { return $null }
  foreach ($key in Get-ChildItem -LiteralPath $Hive -ErrorAction SilentlyContinue) {
    $row = Get-ItemProperty -LiteralPath $key.PSPath -ErrorAction SilentlyContinue
    if ($row -and $row.DisplayName -like "RexDesk*") { return $row }
  }
  return $null
}

function Get-InstalledRexDesk {
  param([switch]$Fresh)
  if (-not $script:InstallCache) { $script:InstallCache = @{ Known = $false; At = [datetime]::MinValue; Value = $null } }
  if (-not $Fresh -and $script:InstallCache.Known -and ((Get-Date) - $script:InstallCache.At).TotalSeconds -lt 4) {
    return $script:InstallCache.Value
  }
  $row = Find-RexDeskUninstall "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall"
  if (-not $row) { $row = Find-RexDeskUninstall "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall" }
  if (-not $row) { $row = Find-RexDeskUninstall "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" }
  $value = $null
  if ($row) {
    $exe = (([string]$row.DisplayIcon) -split ",")[0].Trim().Trim('"')
    $dir = if ($exe) { Split-Path -Parent $exe } else { "" }
    $asar = if ($dir) { Join-Path $dir "resources\app.asar" } else { "" }
    $edition = if ($asar) { Get-RexDeskEdition $asar } else { "unknown" }
    $value = [pscustomobject]@{ Version = [string]$row.DisplayVersion; Exe = $exe; Edition = $edition }
  }
  $script:InstallCache.Known = $true
  $script:InstallCache.At = Get-Date
  $script:InstallCache.Value = $value
  return $value
}

function Format-ByteCount([int64]$Bytes) {
  if ($Bytes -ge 1GB) { return ("{0:N1} GB" -f ($Bytes / 1GB)) }
  if ($Bytes -ge 1MB) { return ("{0:N0} MB" -f ($Bytes / 1MB)) }
  if ($Bytes -gt 0) { return ("{0:N0} KB" -f ($Bytes / 1KB)) }
  return ""
}

function Update-FriendsFeed([string]$Key, [switch]$Fresh) {
  if (-not $Key) {
    $State.feedError = "This RexApps folder is missing friends.key, so the Friends feed cannot be checked."
    $State.version = ""
    $State.file = ""
    $State.sha512 = ""
    $State.size = [int64]0
    return
  }
  if (-not $Fresh -and $State.feedAt -gt (Get-Date).AddSeconds(-45) -and ($State.version -or $State.feedError)) { return }
  try {
    Add-Type -AssemblyName System.Net.Http -ErrorAction SilentlyContinue
    $client = New-Object System.Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    $client.DefaultRequestHeaders.TryAddWithoutValidation("x-rexdesk-key", $Key) | Out-Null
    $response = $client.GetAsync($FeedUrl).GetAwaiter().GetResult()
    $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $client.Dispose()
    if (-not $response.IsSuccessStatusCode) {
      $State.feedError = "The Friends feed refused the request ($([int]$response.StatusCode))."
      $State.version = ""
      $State.file = ""
      $State.feedAt = Get-Date
      return
    }
    $version = ""
    $file = ""
    $sha = ""
    $size = [int64]0
    if ($text -match '(?m)^version:\s*[''"]?([0-9][^''"\s#]*)') { $version = $Matches[1] }
    if ($text -match '(?m)^path:\s*[''"]?([^\r\n''"]+)') { $file = $Matches[1].Trim() }
    if ($text -match '(?m)^path:\s*[^\r\n]+\r?\nsha512:\s*(\S+)') { $sha = $Matches[1].Trim() }
    if ($text -match '(?m)^[\t ]*size:\s*(\d+)') { $size = [int64]$Matches[1] }
    if (-not $version -or $file -notmatch '^RexDesk-Friends-Setup-[\d.]+\.exe$') {
      $State.feedError = "The Friends feed did not name a Friends installer."
      $State.version = ""
      $State.file = ""
      $State.feedAt = Get-Date
      return
    }
    $State.version = $version
    $State.file = $file
    $State.sha512 = $sha
    $State.size = $size
    $State.feedError = ""
    $State.feedAt = Get-Date
  } catch {
    $State.feedError = "Could not reach the Friends feed."
    $State.version = ""
    $State.file = ""
    $State.feedAt = Get-Date
  }
}

function New-Job {
  return [hashtable]::Synchronized(@{
    phase = "idle"; percent = 0; message = ""; version = ""; file = ""; url = ""
    sha512 = ""; size = [int64]0; feedError = ""; feedAt = [datetime]::MinValue
  })
}
$script:NotesJob = New-Job
$script:HidesJob = New-Job
$script:YtsJob = New-Job
$script:MessagesJob = New-Job
$script:RainJob = New-Job
$script:More = @{
  surfshark = New-Job
  brave = New-Job
  recomp = New-Job
  dolphin = New-Job
}
$script:HubJob = New-Job
$script:HubControl = [hashtable]::Synchronized(@{ exit = $false; skipRestart = $false })

function Get-KeyFile([string]$Name) {
  $path = Join-Path $Root $Name
  if (-not (Test-Path -LiteralPath $path)) { return "" }
  $line = Get-Content -LiteralPath $path -TotalCount 1
  return ([string]$line).Trim()
}

function Find-Uninstall([string]$Name, [switch]$Exact) {
  foreach ($hive in @(
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall",
    "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
  )) {
    if (-not (Test-Path -LiteralPath $hive)) { continue }
    foreach ($key in Get-ChildItem -LiteralPath $hive -ErrorAction SilentlyContinue) {
      $row = Get-ItemProperty -LiteralPath $key.PSPath -ErrorAction SilentlyContinue
      $hit = $row -and (($Exact -and $row.DisplayName -eq $Name) -or ((-not $Exact) -and $row.DisplayName -like "$Name*"))
      if ($hit) { return $row }
    }
  }
  return $null
}

function Get-InstalledNamed([string]$Name, [switch]$Exact) {
  $row = Find-Uninstall $Name -Exact:$Exact
  if (-not $row) { return $null }
  $exe = (([string]$row.DisplayIcon) -split ",")[0].Trim().Trim('"')
  return [pscustomobject]@{ Version = [string]$row.DisplayVersion; Exe = $exe; Edition = "" }
}

function Get-RememberedExe([string]$ExeName) {
  $file = Join-Path $Root ($ExeName + ".path")
  if (-not (Test-Path -LiteralPath $file)) { return $null }
  $path = ([string](Get-Content -LiteralPath $file -TotalCount 1)).Trim()
  if ($path -and (Test-Path -LiteralPath $path) -and ([IO.Path]::GetFileName($path) -eq $ExeName)) { return $path }
  return $null
}

function Select-DolphinExe {
  $picker = Join-Path $env:TEMP "RexApps\pick-dolphin.ps1"
  New-Item -ItemType Directory -Force -Path (Split-Path -Parent $picker) | Out-Null
  Set-Content -LiteralPath $picker -Encoding ascii -Value @'
Add-Type -AssemblyName System.Windows.Forms
$dialog = New-Object System.Windows.Forms.OpenFileDialog
$dialog.Title = "Find Dolphin.exe"
$dialog.Filter = "Dolphin.exe|Dolphin.exe"
$dialog.FileName = "Dolphin.exe"
$dialog.CheckFileExists = $true
if ($dialog.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { [Console]::Out.WriteLine($dialog.FileName) }
'@
  $path = ([string](& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File $picker)).Trim()
  if (-not $path -or [IO.Path]::GetFileName($path) -ne "Dolphin.exe" -or -not (Test-Path -LiteralPath $path)) { return "" }
  Set-Content -LiteralPath (Join-Path $Root "Dolphin.exe.path") -Value $path -Encoding ascii
  return $path
}

function Resolve-AppExe([string]$FolderName, [string]$ExeName) {
  $name = $ExeName -replace "\.exe$", ""
  $candidates = @(Get-RememberedExe $ExeName)
  $candidates += Join-Path $env:LOCALAPPDATA "Programs\$FolderName\$ExeName"
  $proc = Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object { $_.Path } | Select-Object -First 1
  if ($proc) { $candidates += $proc.Path }
  $shell = $null
  foreach ($root in @(
    "$env:APPDATA\Microsoft\Windows\Start Menu\Programs",
    "$env:ProgramData\Microsoft\Windows\Start Menu\Programs",
    "$env:USERPROFILE\Desktop"
  )) {
    if (-not (Test-Path -LiteralPath $root)) { continue }
    foreach ($lnk in Get-ChildItem -LiteralPath $root -Filter "$name.lnk" -Recurse -ErrorAction SilentlyContinue) {
      if (-not $shell) { $shell = New-Object -ComObject WScript.Shell }
      $target = $shell.CreateShortcut($lnk.FullName).TargetPath
      if ($target) { $candidates += $target }
    }
  }
  $candidates += @(
    "R:\RexApps\5. Windows Apps\$FolderName\dist\public\$ExeName",
    "R:\RexApps\5. Windows Apps\$FolderName\dist\$FolderName\$ExeName",
    "R:\RexApps\5. Windows Apps\$FolderName\dist\$ExeName"
  )
  foreach ($path in $candidates) {
    if ($path -and (Test-Path -LiteralPath $path)) { return $path }
  }
  return $null
}

function Get-InstalledFolder([string]$FolderName, [string]$ExeName) {
  $exe = Resolve-AppExe $FolderName $ExeName
  if (-not $exe) { return $null }
  $dir = Split-Path -Parent $exe
  $version = ""
  $versionFile = Join-Path $dir "rexapps-version.txt"
  if (Test-Path -LiteralPath $versionFile) { $version = ([string](Get-Content -LiteralPath $versionFile -TotalCount 1)).Trim() }
  if (-not $version -and $ExeName -eq "Dolphin.exe") {
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    foreach ($raw in @($info.ProductVersion, $info.FileVersion, (Split-Path -Leaf $dir))) {
      if ($raw -match "(\d{4}[a-z]?)") { $version = $Matches[1]; break }
    }
  }
  if (-not $version) {
    $raw = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion
    if ($raw -match "(\d+\.\d+\.\d+)") { $version = $Matches[1] }
  }
  return [pscustomobject]@{ Version = $version; Exe = $exe; Edition = "" }
}

function Get-UpdateDir($Installed, [string]$Fallback) {
  if ($Installed -and $Installed.Exe -and (Test-Path -LiteralPath $Installed.Exe)) {
    return (Split-Path -Parent $Installed.Exe)
  }
  return $Fallback
}

function Get-VersionAction($Installed, [string]$Available) {
  if (-not $Available) { return "unknown" }
  if (-not $Installed) { return "install" }
  if ((Compare-Version $Available $Installed.Version) -gt 0) { return "update" }
  return "current"
}

function Update-YmlFeed($Job, [string]$FeedUrl, [string]$Key, [string]$HeaderName, [string]$FilePattern, [string]$MissingKey, [switch]$Fresh) {
  if (-not $Key) { $Job.feedError = $MissingKey; $Job.version = ""; $Job.file = ""; $Job.url = ""; return }
  if (-not $Fresh -and $Job.feedAt -gt (Get-Date).AddSeconds(-45) -and ($Job.version -or $Job.feedError)) { return }
  try {
    Add-Type -AssemblyName System.Net.Http -ErrorAction SilentlyContinue
    $client = New-Object System.Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    $client.DefaultRequestHeaders.TryAddWithoutValidation($HeaderName, $Key) | Out-Null
    $response = $client.GetAsync($FeedUrl).GetAwaiter().GetResult()
    $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $client.Dispose()
    if (-not $response.IsSuccessStatusCode) { throw "The update feed refused the request ($([int]$response.StatusCode))." }
    $version = ""; $file = ""; $sha = ""; $size = [int64]0
    if ($text -match '(?m)^version:\s*[''"]?([0-9][^''"\s#]*)') { $version = $Matches[1] }
    if ($text -match '(?m)^path:\s*[''"]?([^\r\n''"]+)') { $file = $Matches[1].Trim() }
    if ($text -match '(?m)^path:\s*[^\r\n]+\r?\nsha512:\s*(\S+)') { $sha = $Matches[1].Trim() }
    if ($text -match '(?m)^[\t ]*size:\s*(\d+)') { $size = [int64]$Matches[1] }
    if (-not $version -or $file -notmatch $FilePattern) { throw "The update feed did not name an installer." }
    $base = $FeedUrl.Substring(0, $FeedUrl.LastIndexOf("/") + 1)
    $Job.version = $version; $Job.file = $file; $Job.sha512 = $sha; $Job.size = $size; $Job.url = $base + $file; $Job.feedError = ""; $Job.feedAt = Get-Date
  } catch {
    $Job.feedError = $_.Exception.Message
    $Job.version = ""; $Job.file = ""; $Job.url = ""; $Job.feedAt = Get-Date
  }
}

function Update-GitHubFeed($Job, [string]$Repo, [string]$AssetPattern, [string]$Missing, [switch]$Preview, [switch]$Fresh) {
  if (-not $Fresh -and $Job.feedAt -gt (Get-Date).AddSeconds(-45) -and ($Job.version -or $Job.feedError)) { return }
  try {
    Add-Type -AssemblyName System.Net.Http -ErrorAction SilentlyContinue
    $client = New-Object System.Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    $client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "RexApps") | Out-Null
    $client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json") | Out-Null
    $feed = if ($Preview) { "https://api.github.com/repos/$Repo/releases?per_page=8" } else { "https://api.github.com/repos/$Repo/releases/latest" }
    $response = $client.GetAsync($feed).GetAwaiter().GetResult()
    $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $client.Dispose()
    if ([int]$response.StatusCode -eq 404) { throw $Missing }
    if (-not $response.IsSuccessStatusCode) { throw "GitHub refused the release check ($([int]$response.StatusCode))." }
    $payload = $text | ConvertFrom-Json
    $release = $payload
    if ($Preview) {
      $release = @($payload) | Where-Object {
        -not $_.draft -and @($_.assets | Where-Object { $_.name -match $AssetPattern })
      } | Select-Object -First 1
    }
    $version = ([string]$release.tag_name) -replace "^v", ""
    $asset = @($release.assets) | Where-Object { $_.name -match $AssetPattern } | Select-Object -First 1
    if (-not $version -or -not $asset) { throw $Missing }
    $Job.version = $version
    $Job.file = [string]$asset.name
    $Job.url = [string]$asset.browser_download_url
    $Job.size = [int64]$asset.size
    $Job.sha512 = ""
    $Job.feedError = ""
    $Job.feedAt = Get-Date
  } catch {
    $Job.feedError = $_.Exception.Message
    $Job.version = ""; $Job.file = ""; $Job.url = ""; $Job.feedAt = Get-Date
  }
}

function Update-RexAppsFeed([switch]$Fresh) {
  Update-GitHubFeed $script:HubJob "reptar-rex-u/RexApps" "^RexApps-Setup-.+\.exe$" "RexApps has no setup release yet." -Fresh:$Fresh
  if ($script:HubJob.file) { return }
  Update-GitHubFeed $script:HubJob "reptar-rex-u/RexApps" "^RexApps-.+\.zip$" "RexApps has no remote release yet." -Fresh:$Fresh
}

function Update-FileFeed($Job, [string]$Url, [string]$FileName, [switch]$Fresh) {
  if (-not $Fresh -and $Job.feedAt -gt (Get-Date).AddSeconds(-45) -and ($Job.url -or $Job.feedError)) { return }
  try {
    $request = [Net.WebRequest]::Create($Url)
    $request.Method = "HEAD"
    $request.UserAgent = "RexApps"
    $request.Timeout = 20000
    $response = $request.GetResponse()
    $Job.size = [int64]$response.ContentLength
    $response.Close()
    $Job.url = $Url
    $Job.file = $FileName
    $Job.version = ""
    $Job.sha512 = ""
    $Job.feedError = ""
    $Job.feedAt = Get-Date
  } catch {
    $Job.feedError = "The installer could not be reached."
    $Job.url = ""
    $Job.version = ""
    $Job.feedAt = Get-Date
  }
}

function Update-DolphinFeed($Job, [switch]$Fresh) {
  if (-not $Fresh -and $Job.feedAt -gt (Get-Date).AddSeconds(-45) -and ($Job.version -or $Job.feedError)) { return }
  try {
    Add-Type -AssemblyName System.Net.Http -ErrorAction SilentlyContinue
    $client = New-Object System.Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    $client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "RexApps") | Out-Null
    $response = $client.GetAsync("https://dolphin-emu.org/update/latest/beta/").GetAwaiter().GetResult()
    $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $client.Dispose()
    if (-not $response.IsSuccessStatusCode) { throw "Dolphin refused the update check ($([int]$response.StatusCode))." }
    $release = $text | ConvertFrom-Json
    $asset = @($release.artifacts) | Where-Object { $_.system -eq "Windows x64" } | Select-Object -First 1
    if (-not $release.shortrev -or -not $asset) { throw "Dolphin did not publish a Windows build." }
    $Job.version = [string]$release.shortrev
    $Job.url = [string]$asset.url
    $Job.file = [IO.Path]::GetFileName($Job.url)
    $Job.sha512 = ""
    $Job.size = [int64]0
    $Job.feedError = ""
    $Job.feedAt = Get-Date
  } catch {
    $Job.feedError = $_.Exception.Message
    $Job.version = ""
    $Job.url = ""
    $Job.feedAt = Get-Date
  }
}

function Expand-SevenZip([string]$Archive, [string]$Destination) {
  $seven = "$env:ProgramFiles\7-Zip\7z.exe"
  if (-not (Test-Path -LiteralPath $seven)) { $seven = "${env:ProgramFiles(x86)}\7-Zip\7z.exe" }
  if (-not (Test-Path -LiteralPath $seven)) {
    $seven = Join-Path $env:TEMP "RexApps\7zr.exe"
    if (-not (Test-Path -LiteralPath $seven)) {
      New-Item -ItemType Directory -Force -Path (Split-Path -Parent $seven) | Out-Null
      Add-Type -AssemblyName System.Net.Http -ErrorAction SilentlyContinue
      $client = New-Object System.Net.Http.HttpClient
      $client.Timeout = [TimeSpan]::FromMinutes(2)
      $client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "RexApps") | Out-Null
      $bytes = $client.GetByteArrayAsync("https://www.7-zip.org/a/7zr.exe").GetAwaiter().GetResult()
      $client.Dispose()
      [IO.File]::WriteAllBytes($seven, $bytes)
    }
  }
  New-Item -ItemType Directory -Force -Path $Destination | Out-Null
  $proc = Start-Process -FilePath $seven -ArgumentList "x `"$Archive`" `"-o$Destination`" -y" -Wait -PassThru -WindowStyle Hidden
  if ($proc.ExitCode -ne 0) { throw "The archive could not be opened." }
}

function Get-AppObject([string]$Id, [string]$Name, [string]$Icon, $Installed, $Job, [string]$Section = "rexapps", [switch]$Self) {
  $available = if ($Job.feedError) { "" } else { [string]$Job.version }
  $action = if ($Id -eq "rexdesk") { Get-RexDeskAction $Installed $available } else { Get-VersionAction $Installed $available }
  if ($Self) {
    if (-not $Job.url) { $action = "unknown" }
    elseif ($Installed) { $action = "self"; $available = "" }
    else { $action = "install" }
  }
  $installedFlag = if ($Installed) { "true" } else { "false" }
  $selfFlag = if ($Self) { "true" } else { "false" }
  $edition = Json-Escape $(if ($Installed) { $Installed.Edition } else { "" })
  $jobJson = '{"phase":"' + (Json-Escape ([string]$Job.phase)) + '","percent":' + [int]$Job.percent + ',"message":"' + (Json-Escape ([string]$Job.message)) + '"}'
  return '{"id":"' + $Id + '","name":"' + $Name + '","section":"' + $Section + '","icon":"' + $Icon + '","installed":' + $installedFlag + ',"updatesItself":' + $selfFlag + ',"installedVersion":"' + (Json-Escape $(if ($Installed) { $Installed.Version } else { "" })) + '","installedEdition":"' + $edition + '","availableVersion":"' + (Json-Escape $available) + '","sizeLabel":"' + (Json-Escape (Format-ByteCount ([int64]$Job.size))) + '","feedError":"' + (Json-Escape ([string]$Job.feedError)) + '","action":"' + $action + '","job":' + $jobJson + '}'
}

function Test-DownloadBusy {
  foreach ($job in @($State, $script:NotesJob, $script:HidesJob, $script:YtsJob, $script:MessagesJob, $script:RainJob, $script:HubJob) + @($script:More.Values)) {
    if ($job.phase -eq "downloading" -or $job.phase -eq "installing") { return $true }
  }
  return $false
}

function Start-RemoteApply([string]$Id, $Job, $Installed, [string]$Mode, [string]$ProcessName, [string]$HeaderName, [string]$HeaderValue, [string]$InstallDir, [string]$ExeName, [string]$SetupArgs, [switch]$Elevate, [switch]$SelfOnly, [switch]$Exact, [string]$CheckName) {
  if (Test-DownloadBusy) {
    return @{ Status = 409; Body = '{"error":"An install is already running."}' }
  }
  if ($SelfOnly -and $Installed) {
    return @{ Status = 200; Body = '{"ok":true,"action":"self"}' }
  }
  if (-not $Job.url) {
    $Job.phase = "error"; $Job.message = [string]$Job.feedError
    return @{ Status = 502; Body = '{"error":"No remote installer is available."}' }
  }
  if ((Get-VersionAction $Installed ([string]$Job.version)) -eq "current" -and $Id -ne "rexdesk") {
    $Job.phase = "idle"; $Job.message = ""
    return @{ Status = 200; Body = '{"ok":true,"action":"current"}' }
  }
  $Job.phase = "downloading"; $Job.percent = 0; $Job.message = "Starting the download."
  $spec = @{
    name = $Id; mode = $Mode; process = $ProcessName; url = [string]$Job.url; file = [string]$Job.file
    sha512 = [string]$Job.sha512; version = [string]$Job.version; headerName = $HeaderName; headerValue = $HeaderValue
    installDir = $InstallDir; exeName = $ExeName; args = $SetupArgs; elevate = [bool]$Elevate; exact = [bool]$Exact
    checkName = $(if ($CheckName) { $CheckName } else { $ProcessName })
  }
  $iss = [System.Management.Automation.Runspaces.InitialSessionState]::CreateDefault()
  foreach ($fn in @("Compare-Version", "Test-InstallerHash", "Find-Uninstall", "Get-InstalledNamed", "Expand-SevenZip")) {
    $iss.Commands.Add((New-Object System.Management.Automation.Runspaces.SessionStateFunctionEntry($fn, (Get-Command $fn).ScriptBlock.ToString())))
  }
  $runspace = [runspacefactory]::CreateRunspace($iss)
  $runspace.Open()
  $worker = [powershell]::Create()
  $worker.Runspace = $runspace
  $null = $worker.AddScript({
    param($Job, $Spec, $Control)
    $ErrorActionPreference = "Stop"
    try {
      Add-Type -AssemblyName System.Net.Http -ErrorAction SilentlyContinue
      $destDir = Join-Path $env:TEMP "RexApps"
      New-Item -ItemType Directory -Force -Path $destDir | Out-Null
      $dest = Join-Path $destDir $Spec.file
      $part = "$dest.download"
      $have = $false
      if ((Test-Path -LiteralPath $dest) -and (Test-InstallerHash $dest $Spec.sha512)) { $have = $true }
      if (-not $have) {
        $client = New-Object System.Net.Http.HttpClient
        $client.Timeout = [TimeSpan]::FromMinutes(45)
        $client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "RexApps") | Out-Null
        if ($Spec.headerName -and $Spec.headerValue) { $client.DefaultRequestHeaders.TryAddWithoutValidation($Spec.headerName, $Spec.headerValue) | Out-Null }
        $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Get, $Spec.url)
        $response = $client.SendAsync($request, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        if (-not $response.IsSuccessStatusCode) { throw "The download was refused ($([int]$response.StatusCode))." }
        $total = [int64]$response.Content.Headers.ContentLength
        $inputStream = $response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        $output = [IO.File]::Create($part)
        try {
          $buffer = New-Object byte[] 262144
          $got = [int64]0
          while (($read = $inputStream.Read($buffer, 0, $buffer.Length)) -gt 0) {
            $output.Write($buffer, 0, $read)
            $got += $read
            if ($total -gt 0) { $Job.percent = [int][Math]::Min(100, ($got * 100 / $total)) }
            $Job.message = "Downloading $($Spec.file)."
          }
        } finally { $output.Dispose(); $inputStream.Dispose(); $client.Dispose() }
        if (-not (Test-InstallerHash $part $Spec.sha512)) {
          Remove-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue
          throw "The download did not match the feed and was discarded."
        }
        Move-Item -LiteralPath $part -Destination $dest -Force
      }
      $Job.phase = "installing"; $Job.percent = 100; $Job.message = "Installing $($Spec.version)."
      if ($Spec.process) { Get-Process -Name $Spec.process -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Seconds 1 }
      if ($Spec.mode -eq "nsis" -or $Spec.mode -eq "setup") {
        $argList = $(if ($Spec.args) { $Spec.args } elseif ($Spec.mode -eq "nsis") { "/S /currentuser" } else { "" })
        $start = @{ FilePath = $dest; Wait = $true; PassThru = $true }
        if ($argList) { $start.ArgumentList = $argList }
        if ($Spec.elevate) { $start.Verb = "RunAs" }
        $proc = Start-Process @start
        $lookup = $(if ($Spec.checkName) { $Spec.checkName } elseif ($Spec.process -eq "RexNotes") { "RexNotes" } else { $Spec.process })
        $installed = if ($Spec.exact) { Get-InstalledNamed $lookup -Exact } else { Get-InstalledNamed $lookup }
        if (-not $installed -or (($Spec.mode -eq "nsis") -and (Compare-Version $installed.Version $Spec.version) -lt 0)) {
          throw "The installer exited with code $($proc.ExitCode)."
        }
        if ($Spec.mode -eq "nsis" -and $installed.Exe -and (Test-Path -LiteralPath $installed.Exe)) { Start-Process -FilePath $installed.Exe | Out-Null }
        $Job.message = "$lookup $($installed.Version) is installed."
      } elseif ($Spec.mode -eq "7z") {
        $extract = Join-Path $destDir ("extract-" + $Spec.name)
        if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
        Expand-SevenZip $dest $extract
        $found = Get-ChildItem -LiteralPath $extract -Filter $Spec.exeName -Recurse | Select-Object -First 1
        if (-not $found) { throw "The download did not contain $($Spec.exeName)." }
        New-Item -ItemType Directory -Force -Path $Spec.installDir | Out-Null
        foreach ($item in Get-ChildItem -LiteralPath $found.DirectoryName) {
          if (@("User", "portable.txt") -contains $item.Name) { continue }
          Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $Spec.installDir $item.Name) -Recurse -Force
        }
        Set-Content -LiteralPath (Join-Path $Spec.installDir "rexapps-version.txt") -Value $Spec.version -Encoding ascii
        $exe = Join-Path $Spec.installDir $Spec.exeName
        $shortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$($Spec.process).lnk"
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut($shortcut)
        $link.TargetPath = $exe
        $link.WorkingDirectory = $Spec.installDir
        $link.Save()
        Start-Process -FilePath $exe | Out-Null
        $Job.message = "$($Spec.process) $($Spec.version) is installed."
      } elseif ($Spec.mode -eq "hubsetup") {
        Start-Process -FilePath $dest -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE=1 /DIR=`"$($Spec.installDir)`"" | Out-Null
        $Job.message = "RexApps $($Spec.version) setup is running. Restarting."
        if ($Control) { $Control.skipRestart = $true; $Control.exit = $true }
      } elseif ($Spec.mode -eq "hub") {
        $extract = Join-Path $destDir ("extract-" + $Spec.name)
        if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($dest, $extract)
        $source = $extract
        if (-not (Test-Path -LiteralPath (Join-Path $extract "Start-RexApps.ps1"))) {
          $nested = Get-ChildItem -LiteralPath $extract -Directory | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName "Start-RexApps.ps1") } | Select-Object -First 1
          if ($nested) { $source = $nested.FullName }
        }
        if (-not (Test-Path -LiteralPath (Join-Path $source "Start-RexApps.ps1"))) { throw "The download is not a RexApps update." }
        foreach ($item in Get-ChildItem -LiteralPath $source) {
          if ($item.Name -like "*.key" -or $item.Name -like "*.path") { continue }
          Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $Spec.installDir $item.Name) -Recurse -Force
        }
        $Job.message = "RexApps $($Spec.version) is installed. Restarting."
        if ($Control) { $Control.exit = $true }
      } else {
        $extract = Join-Path $destDir ("extract-" + $Spec.name)
        if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($dest, $extract)
        New-Item -ItemType Directory -Force -Path $Spec.installDir | Out-Null
        $keep = @("data", "portable.txt", "settings.json", "rexyts.db", "rexyts.log", "posters")
        foreach ($item in Get-ChildItem -LiteralPath $extract) {
          if ($keep -contains $item.Name) { continue }
          Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $Spec.installDir $item.Name) -Recurse -Force
        }
        Set-Content -LiteralPath (Join-Path $Spec.installDir "rexapps-version.txt") -Value $Spec.version -Encoding ascii
        $exe = Join-Path $Spec.installDir $Spec.exeName
        if (-not (Test-Path -LiteralPath $exe)) { throw "The download did not contain $($Spec.exeName)." }
        $shortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$($Spec.process).lnk"
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut($shortcut)
        $link.TargetPath = $exe
        $link.WorkingDirectory = $Spec.installDir
        $link.Save()
        Start-Process -FilePath $exe | Out-Null
        $Job.message = "$($Spec.process) $($Spec.version) is installed."
      }
      $Job.phase = "ready"; $Job.percent = 100
    } catch {
      $Job.phase = "error"; $Job.percent = 0; $Job.message = $_.Exception.Message
    }
  }).AddArgument($Job).AddArgument($spec).AddArgument($script:HubControl)
  $null = $worker.BeginInvoke()
  return @{ Status = 202; Body = '{"ok":true}' }
}

function Get-RexDeskAction($Installed, [string]$Available) {
  if (-not $Available) { return "unknown" }
  if (-not $Installed) { return "install" }
  if ($Installed.Edition -ne "friends") { return "switch" }
  if ((Compare-Version $Available $Installed.Version) -gt 0) { return "update" }
  return "current"
}

function Json-Escape([string]$Text) {
  if ($null -eq $Text) { return "" }
  return ($Text -replace '\\', '\\' -replace '"', '\"' -replace "`r", '' -replace "`n", '\n' -replace "`t", '\t')
}

function Get-CatalogJson([switch]$Fresh) {
  if ($State.phase -eq "installing" -or $State.phase -eq "ready") { $script:InstallCache.Known = $false }
  $key = Get-FriendsKey
  Update-FriendsFeed $key -Fresh:$Fresh
  $installed = Get-InstalledRexDesk
  $notesKey = Get-KeyFile "notes.key"
  Update-YmlFeed $script:NotesJob "https://rexnotes-updates.reptarrexu.workers.dev/win/latest.yml" $notesKey "x-rexnotes-key" "^RexNotes-Setup-[\d.]+\.exe$" "This RexApps folder is missing notes.key, so RexNotes cannot be checked." -Fresh:$Fresh
  Update-GitHubFeed $script:HidesJob "reptar-rex-u/RexHides" "^RexHides-.+-win-x64\.zip$" "RexHides has no remote release yet." -Fresh:$Fresh
  Update-GitHubFeed $script:YtsJob "reptar-rex-u/RexYTS" "^RexYTS-.+\.zip$" "RexYTS has no remote release yet." -Fresh:$Fresh
  Update-GitHubFeed $script:MessagesJob "reptar-rex-u/RexMessages" "^RexMessages-Setup-[\d.]+\.exe$" "RexMessages has no remote release yet." -Fresh:$Fresh
  Update-GitHubFeed $script:RainJob "reptar-rex-u/RexRain" "^RexRain-[\d.]+\.zip$" "RexRain has no remote release yet." -Fresh:$Fresh
  Update-FileFeed $script:More.surfshark "https://downloads.surfshark.com/windows/latest/SurfsharkSetup.exe" "SurfsharkSetup.exe" -Fresh:$Fresh
  Update-GitHubFeed $script:More.brave "brave/brave-browser" "^BraveBrowserStandaloneSilentSetup\.exe$" "Brave has no Windows installer on the latest release." -Fresh:$Fresh
  Update-GitHubFeed $script:More.recomp "elripalda/RecompLauncher" "^RecompLauncher_.+_x64-setup\.exe$" "Recomp Launcher has no Windows installer yet." -Preview -Fresh:$Fresh
  Update-DolphinFeed $script:More.dolphin -Fresh:$Fresh
  Update-RexAppsFeed -Fresh:$Fresh
  $desk = Get-AppObject "rexdesk" "RexDesk" "rexdesk.png" $installed $State
  $notes = Get-AppObject "rexnotes" "RexNotes" "rexnotes.png" (Get-InstalledNamed "RexNotes") $script:NotesJob
  $hides = Get-AppObject "rexhides" "RexHides" "" (Get-InstalledFolder "RexHides" "RexHides.exe") $script:HidesJob
  $yts = Get-AppObject "rexyts" "RexYTS" "rexyts.png" (Get-InstalledFolder "RexYTS" "RexYTS.exe") $script:YtsJob
  $messages = Get-InstalledNamed "RexMessages"
  if (-not $messages) { $messages = Get-InstalledFolder "RexMessages" "RexMessages.exe" }
  $rain = Get-InstalledFolder "RexRain" "RexRain.exe"
  $messagesApp = Get-AppObject "rexmessages" "RexMessages" "rexmessages.png" $messages $script:MessagesJob
  $rainApp = Get-AppObject "rexrain" "RexRain" "rexrain.png" $rain $script:RainJob
  $surf = Get-AppObject "surfshark" "Surfshark" "" (Get-InstalledNamed "Surfshark") $script:More.surfshark "recommends" -Self
  $brave = Get-AppObject "brave" "Brave" "" (Get-InstalledNamed "Brave" -Exact) $script:More.brave "recommends" -Self
  $recomp = Get-AppObject "recomp" "Recomp Launcher" "" (Get-InstalledNamed "RecompLauncher") $script:More.recomp "gaming"
  $dolphin = Get-AppObject "dolphin" "Dolphin" "" (Get-InstalledFolder "Dolphin" "Dolphin.exe") $script:More.dolphin "gaming"
  $hubAvailable = if ($script:HubJob.feedError) { "" } else { [string]$script:HubJob.version }
  $hubAction = if (-not $hubAvailable) { "unknown" } elseif ((Compare-Version $hubAvailable $HubVersion) -gt 0) { "update" } else { "current" }
  $hubJob = '{"phase":"' + (Json-Escape ([string]$script:HubJob.phase)) + '","percent":' + [int]$script:HubJob.percent + ',"message":"' + (Json-Escape ([string]$script:HubJob.message)) + '"}'
  $hub = '{"version":"' + $HubVersion + '","availableVersion":"' + (Json-Escape $hubAvailable) + '","sizeLabel":"' + (Json-Escape (Format-ByteCount ([int64]$script:HubJob.size))) + '","action":"' + $hubAction + '","feedError":"' + (Json-Escape ([string]$script:HubJob.feedError)) + '","job":' + $hubJob + '}'
  return '{"apps":[' + $desk + ',' + $notes + ',' + $hides + ',' + $yts + ',' + $messagesApp + ',' + $rainApp + ',' + $surf + ',' + $brave + ',' + $recomp + ',' + $dolphin + '],"hub":' + $hub + '}'
}

function Test-InstallerHash([string]$Path, [string]$Expected) {
  if (-not $Expected) { return $true }
  $sha = [Security.Cryptography.SHA512]::Create()
  $stream = [IO.File]::OpenRead($Path)
  try { $hash = $sha.ComputeHash($stream) } finally { $stream.Dispose(); $sha.Dispose() }
  return ([Convert]::ToBase64String($hash) -eq $Expected)
}

function Start-RexDeskApply {
  $key = Get-FriendsKey
  if (-not $key) { return @{ Status = 400; Body = '{"error":"This RexApps folder is missing friends.key."}' } }
  $busy = $false
  [System.Threading.Monitor]::Enter($State.SyncRoot)
  try {
    if ($State.phase -eq "downloading" -or $State.phase -eq "installing") { $busy = $true }
  } finally { [System.Threading.Monitor]::Exit($State.SyncRoot) }
  if ($busy) { return @{ Status = 409; Body = '{"error":"RexDesk is already being installed."}' } }

  Update-FriendsFeed $key -Fresh
  if (-not $State.file) {
    $State.phase = "error"
    $State.percent = 0
    $State.message = [string]$State.feedError
    return @{ Status = 502; Body = '{"error":"The Friends installer is not available."}' }
  }
  $installedNow = Get-InstalledRexDesk -Fresh
  if ((Get-RexDeskAction $installedNow ([string]$State.version)) -eq "current") {
    $State.phase = "idle"
    $State.percent = 0
    $State.message = ""
    return @{ Status = 200; Body = '{"ok":true,"action":"current"}' }
  }
  [System.Threading.Monitor]::Enter($State.SyncRoot)
  try {
    if ($State.phase -eq "downloading" -or $State.phase -eq "installing") { $busy = $true }
    else {
      $State.phase = "downloading"
      $State.percent = 0
      $State.message = "Starting the Friends download."
    }
  } finally { [System.Threading.Monitor]::Exit($State.SyncRoot) }
  if ($busy) { return @{ Status = 409; Body = '{"error":"RexDesk is already being installed."}' } }

  $snapshot = @{
    file = [string]$State.file
    sha512 = [string]$State.sha512
    version = [string]$State.version
  }
  $iss = [System.Management.Automation.Runspaces.InitialSessionState]::CreateDefault()
  foreach ($name in @("Get-RexDeskEdition", "Find-RexDeskUninstall", "Get-InstalledRexDesk", "Compare-Version", "Test-InstallerHash")) {
    $body = (Get-Command $name).ScriptBlock.ToString()
    $iss.Commands.Add((New-Object System.Management.Automation.Runspaces.SessionStateFunctionEntry($name, $body)))
  }
  $runspace = [runspacefactory]::CreateRunspace($iss)
  $runspace.Open()
  $worker = [powershell]::Create()
  $worker.Runspace = $runspace
  $null = $worker.AddScript({
    param($State, $Key, $Feed, $FeedBase)
    $ErrorActionPreference = "Stop"
    try {
      Add-Type -AssemblyName System.Net.Http -ErrorAction SilentlyContinue
      $destDir = Join-Path $env:TEMP "RexApps"
      New-Item -ItemType Directory -Force -Path $destDir | Out-Null
      $dest = Join-Path $destDir $Feed.file
      $part = "$dest.download"
      $have = $false
      if (Test-Path -LiteralPath $dest) {
        $State.message = "Checking the installer already on this PC."
        $State.percent = 100
        if (Test-InstallerHash $dest $Feed.sha512) { $have = $true } else { Remove-Item -LiteralPath $dest -Force }
      }
      if (-not $have) {
        $client = New-Object System.Net.Http.HttpClient
        $client.Timeout = [TimeSpan]::FromMinutes(45)
        $client.DefaultRequestHeaders.TryAddWithoutValidation("x-rexdesk-key", $Key) | Out-Null
        $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Get, ($FeedBase + $Feed.file))
        $response = $client.SendAsync($request, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        if (-not $response.IsSuccessStatusCode) { throw "The Friends download was refused ($([int]$response.StatusCode))." }
        $total = [int64]$response.Content.Headers.ContentLength
        $input = $response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        $output = [IO.File]::Create($part)
        try {
          $buffer = New-Object byte[] 262144
          $got = [int64]0
          while (($read = $input.Read($buffer, 0, $buffer.Length)) -gt 0) {
            $output.Write($buffer, 0, $read)
            $got += $read
            if ($total -gt 0) { $State.percent = [int][Math]::Min(100, ($got * 100 / $total)) }
            $State.message = "Downloading RexDesk Friends $($Feed.version)."
          }
        } finally {
          $output.Dispose()
          $input.Dispose()
          $client.Dispose()
        }
        $State.message = "Checking the download."
        if (-not (Test-InstallerHash $part $Feed.sha512)) {
          Remove-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue
          throw "The download did not match the Friends feed and was discarded."
        }
        Move-Item -LiteralPath $part -Destination $dest -Force
      }
      $State.phase = "installing"
      $State.percent = 100
      $State.message = "Installing RexDesk Friends $($Feed.version)."
      Get-Process -Name "RexDesk" -ErrorAction SilentlyContinue | Stop-Process -Force
      Start-Sleep -Seconds 1
      $proc = Start-Process -FilePath $dest -ArgumentList "/S", "/currentuser" -Wait -PassThru
      $installed = Get-InstalledRexDesk -Fresh
      $ready = $installed -and $installed.Edition -eq "friends" -and (Compare-Version $installed.Version $Feed.version) -ge 0
      if (-not $ready) {
        $found = if ($installed) { "$($installed.Edition) $($installed.Version)" } else { "nothing" }
        throw "The installer exited with code $($proc.ExitCode). This PC shows $found."
      }
      if ($installed.Exe -and (Test-Path -LiteralPath $installed.Exe)) {
        Start-Process -FilePath $installed.Exe | Out-Null
      }
      $State.phase = "ready"
      $State.percent = 100
      $State.message = "RexDesk Friends $($installed.Version) is installed."
    } catch {
      $State.phase = "error"
      $State.percent = 0
      $State.message = $_.Exception.Message
    }
  }).AddArgument($State).AddArgument($key).AddArgument($snapshot).AddArgument($FeedBase)
  $null = $worker.BeginInvoke()
  return @{ Status = 202; Body = '{"ok":true}' }
}

function Send-Http($Stream, [int]$Status, [string]$Type, [string]$Body) {
  $reason = @{ 200 = "OK"; 202 = "Accepted"; 400 = "Bad Request"; 404 = "Not Found"; 409 = "Conflict"; 500 = "Error"; 502 = "Bad Gateway" }[$Status]
  if (-not $reason) { $reason = "Error" }
  $bytes = [Text.Encoding]::UTF8.GetBytes($Body)
  $head = "HTTP/1.1 $Status $reason`r`nContent-Type: $Type`r`nContent-Length: $($bytes.Length)`r`nConnection: close`r`nCache-Control: no-store`r`n`r`n"
  $headBytes = [Text.Encoding]::ASCII.GetBytes($head)
  $Stream.Write($headBytes, 0, $headBytes.Length)
  if ($bytes.Length -gt 0) { $Stream.Write($bytes, 0, $bytes.Length) }
}

function Read-HttpHeaders($Stream) {
  $data = New-Object System.Collections.Generic.List[byte]
  $one = New-Object byte[] 1
  while ($data.Count -lt 32768) {
    $n = $Stream.Read($one, 0, 1)
    if ($n -le 0) { break }
    $data.Add($one[0])
    $c = $data.Count
    if ($c -ge 4 -and $data[$c - 4] -eq 13 -and $data[$c - 3] -eq 10 -and $data[$c - 2] -eq 13 -and $data[$c - 1] -eq 10) { break }
  }
  return [Text.Encoding]::ASCII.GetString($data.ToArray())
}

function Invoke-Client($Client) {
  $stream = $Client.GetStream()
  $stream.ReadTimeout = 8000
  $stream.WriteTimeout = 15000
  $raw = Read-HttpHeaders $stream
  if (-not $raw) { return }
  $lines = $raw -split "`r`n"
  $parts = $lines[0].Split(" ")
  $method = $parts[0]
  $target = if ($parts.Length -gt 1) { $parts[1] } else { "/" }
  $uri = $target.Split("?")[0]
  $query = if ($target.Contains("?")) { $target.Substring($target.IndexOf("?") + 1) } else { "" }
  $headers = @{}
  foreach ($line in $lines | Select-Object -Skip 1) {
    $cut = $line.IndexOf(":")
    if ($cut -gt 0) { $headers[$line.Substring(0, $cut).Trim().ToLowerInvariant()] = $line.Substring($cut + 1).Trim() }
  }
  $files = @{
    "/" = "index.html"
    "/index.html" = "index.html"
    "/styles.css" = "styles.css"
    "/app.js" = "app.js"
    "/rexdesk.png" = "rexdesk.png"
    "/rexnotes.png" = "rexnotes.png"
    "/rexyts.png" = "rexyts.png"
    "/rexmessages.png" = "rexmessages.png"
    "/rexrain.png" = "rexrain.png"
  }
  $types = @{
    ".html" = "text/html; charset=utf-8"
    ".css" = "text/css; charset=utf-8"
    ".js" = "text/javascript; charset=utf-8"
    ".png" = "image/png"
  }
  if ($method -eq "GET" -and $files.ContainsKey($uri)) {
    $name = $files[$uri]
    $path = Join-Path $Web $name
    if (-not (Test-Path -LiteralPath $path)) { Send-Http $stream 404 "text/plain; charset=utf-8" "Not found"; return }
    $ext = [IO.Path]::GetExtension($name)
    $bytes = [IO.File]::ReadAllBytes($path)
    $reason = "OK"
    $head = "HTTP/1.1 200 $reason`r`nContent-Type: $($types[$ext])`r`nContent-Length: $($bytes.Length)`r`nConnection: close`r`nCache-Control: no-store`r`n`r`n"
    $headBytes = [Text.Encoding]::ASCII.GetBytes($head)
    $stream.Write($headBytes, 0, $headBytes.Length)
    $stream.Write($bytes, 0, $bytes.Length)
    return
  }
  if ($method -eq "GET" -and $uri -eq "/api/catalog") {
    $fresh = $query -match "(^|&)refresh=1($|&)"
    $json = Get-CatalogJson -Fresh:$fresh
    Send-Http $stream 200 "application/json; charset=utf-8" $json
    return
  }
  if ($method -eq "POST" -and $uri -eq "/api/apps/dolphin/find") {
    if ($headers["x-rexapps"] -ne "1") { Send-Http $stream 400 "application/json; charset=utf-8" '{"error":"Missing app header."}'; return }
    $picked = Select-DolphinExe
    if (-not $picked) { Send-Http $stream 200 "application/json; charset=utf-8" '{"ok":false}'; return }
    Send-Http $stream 200 "application/json; charset=utf-8" '{"ok":true}'
    return
  }
  if ($method -eq "POST" -and $uri -eq "/api/hub/apply") {
    if ($headers["x-rexapps"] -ne "1") { Send-Http $stream 400 "application/json; charset=utf-8" '{"error":"Missing app header."}'; return }
    Update-RexAppsFeed -Fresh
    $hubMode = if ([string]$script:HubJob.file -like "*.exe") { "hubsetup" } else { "hub" }
    $result = Start-RemoteApply "rexapps" $script:HubJob ([pscustomobject]@{ Version = $HubVersion }) $hubMode "" "" "" $Root ""
    Send-Http $stream $result.Status "application/json; charset=utf-8" $result.Body
    return
  }
  if ($method -eq "POST" -and $uri -match "^/api/apps/(rexdesk|rexnotes|rexhides|rexyts|rexmessages|rexrain|surfshark|brave|recomp|dolphin)/apply$") {
    if ($headers["x-rexapps"] -ne "1") { Send-Http $stream 400 "application/json; charset=utf-8" '{"error":"Missing app header."}'; return }
    $appId = $Matches[1]
    if ($appId -eq "rexdesk") { $result = Start-RexDeskApply }
    elseif ($appId -eq "rexnotes") {
      Update-YmlFeed $script:NotesJob "https://rexnotes-updates.reptarrexu.workers.dev/win/latest.yml" (Get-KeyFile "notes.key") "x-rexnotes-key" "^RexNotes-Setup-[\d.]+\.exe$" "This RexApps folder is missing notes.key, so RexNotes cannot be checked." -Fresh
      $result = Start-RemoteApply "rexnotes" $script:NotesJob (Get-InstalledNamed "RexNotes") "nsis" "RexNotes" "x-rexnotes-key" (Get-KeyFile "notes.key") "" ""
    } elseif ($appId -eq "rexhides") {
      Update-GitHubFeed $script:HidesJob "reptar-rex-u/RexHides" "^RexHides-.+-win-x64\.zip$" "RexHides has no remote release yet." -Fresh
      $hidesNow = Get-InstalledFolder "RexHides" "RexHides.exe"
      $result = Start-RemoteApply "rexhides" $script:HidesJob $hidesNow "zip" "RexHides" "" "" (Get-UpdateDir $hidesNow (Join-Path $env:LOCALAPPDATA "Programs\RexHides")) "RexHides.exe"
    } elseif ($appId -eq "rexyts") {
      Update-GitHubFeed $script:YtsJob "reptar-rex-u/RexYTS" "^RexYTS-.+\.zip$" "RexYTS has no remote release yet." -Fresh
      $ytsNow = Get-InstalledFolder "RexYTS" "RexYTS.exe"
      $result = Start-RemoteApply "rexyts" $script:YtsJob $ytsNow "zip" "RexYTS" "" "" (Get-UpdateDir $ytsNow (Join-Path $env:LOCALAPPDATA "Programs\RexYTS")) "RexYTS.exe"
    } elseif ($appId -eq "rexmessages") {
      Update-GitHubFeed $script:MessagesJob "reptar-rex-u/RexMessages" "^RexMessages-Setup-[\d.]+\.exe$" "RexMessages has no remote release yet." -Fresh
      $messagesNow = Get-InstalledNamed "RexMessages"
      if (-not $messagesNow) { $messagesNow = Get-InstalledFolder "RexMessages" "RexMessages.exe" }
      $result = Start-RemoteApply "rexmessages" $script:MessagesJob $messagesNow "nsis" "RexMessages" "" "" "" "" "/S" -CheckName "RexMessages"
    } elseif ($appId -eq "rexrain") {
      Update-GitHubFeed $script:RainJob "reptar-rex-u/RexRain" "^RexRain-[\d.]+\.zip$" "RexRain has no remote release yet." -Fresh
      $rainNow = Get-InstalledFolder "RexRain" "RexRain.exe"
      $rainExe = if ($rainNow) { $rainNow.Exe } else { "" }
      if ($rainExe -and (Test-Path -LiteralPath $rainExe)) { Start-Process -FilePath $rainExe -ArgumentList "--stop" -Wait -WindowStyle Hidden -ErrorAction SilentlyContinue }
      $result = Start-RemoteApply "rexrain" $script:RainJob $rainNow "zip" "RexRain" "" "" (Get-UpdateDir $rainNow (Join-Path $env:LOCALAPPDATA "Programs\RexRain")) "RexRain.exe"
    } elseif ($appId -eq "surfshark") {
      Update-FileFeed $script:More.surfshark "https://downloads.surfshark.com/windows/latest/SurfsharkSetup.exe" "SurfsharkSetup.exe" -Fresh
      $result = Start-RemoteApply "surfshark" $script:More.surfshark (Get-InstalledNamed "Surfshark") "setup" "" "" "" "" "" "/exenoui /quiet /norestart" -Elevate -SelfOnly -CheckName "Surfshark"
    } elseif ($appId -eq "brave") {
      Update-GitHubFeed $script:More.brave "brave/brave-browser" "^BraveBrowserStandaloneSilentSetup\.exe$" "Brave has no Windows installer on the latest release." -Fresh
      $result = Start-RemoteApply "brave" $script:More.brave (Get-InstalledNamed "Brave" -Exact) "setup" "" "" "" "" "" "" -SelfOnly -Exact -CheckName "Brave"
    } elseif ($appId -eq "recomp") {
      Update-GitHubFeed $script:More.recomp "elripalda/RecompLauncher" "^RecompLauncher_.+_x64-setup\.exe$" "Recomp Launcher has no Windows installer yet." -Preview -Fresh
      $result = Start-RemoteApply "recomp" $script:More.recomp (Get-InstalledNamed "RecompLauncher") "nsis" "recomplauncher" "" "" "" "" "/S" -CheckName "RecompLauncher"
    } else {
      Update-DolphinFeed $script:More.dolphin -Fresh
      $dolphinNow = Get-InstalledFolder "Dolphin" "Dolphin.exe"
      $result = Start-RemoteApply "dolphin" $script:More.dolphin $dolphinNow "7z" "Dolphin" "" "" (Get-UpdateDir $dolphinNow (Join-Path $env:LOCALAPPDATA "Programs\Dolphin")) "Dolphin.exe"
    }
    Send-Http $stream $result.Status "application/json; charset=utf-8" $result.Body
    return
  }
  Send-Http $stream 404 "application/json; charset=utf-8" '{"error":"Not found"}'
}

$createdNew = $false
$mutex = New-Object System.Threading.Mutex($true, "Local\RexApps", [ref]$createdNew)
if (-not $createdNew) {
  if (-not $env:REXAPPS_QUIET) { Start-Process "http://127.0.0.1:$Port/" }
  exit 0
}

$listener = New-Object System.Net.Sockets.TcpListener([Net.IPAddress]::Parse("127.0.0.1"), $Port)
try {
  $listener.Start()
} catch {
  Write-Host "RexApps could not listen on 127.0.0.1:$Port."
  exit 1
}
if (-not $env:REXAPPS_QUIET) { Start-Process "http://127.0.0.1:$Port/" }
Write-Host "RexApps is at http://127.0.0.1:$Port/"
Write-Host "Close this window to stop it."
while ($true) {
  if ($script:HubControl.exit) { break }
  if (-not $listener.Pending) { Start-Sleep -Milliseconds 200; continue }
  $client = $listener.AcceptTcpClient()
  try { Invoke-Client $client } catch { }
  finally { $client.Close() }
}
if ($script:HubControl.exit) {
  $listener.Stop()
  if ($mutex) { $mutex.ReleaseMutex() | Out-Null; $mutex.Dispose() }
  if (-not $script:HubControl.skipRestart) {
    Start-Process -FilePath "powershell.exe" -ArgumentList "-NoProfile","-ExecutionPolicy","Bypass","-Command","`$env:REXAPPS_QUIET='1'; & '$Root\Start-RexApps.ps1'" -WindowStyle Hidden
  }
  exit 0
}

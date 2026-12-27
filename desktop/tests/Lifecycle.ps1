# Run after Build.ps1 -TestInstall. No catalog installers or credentials are used.
param([switch]$SkipLaunch)
$ErrorActionPreference = 'Stop'
$setup = Join-Path $PSScriptRoot '..\out\QA-Setup.exe'
$legacy = Join-Path $PSScriptRoot '..\out\Legacy-QA-Setup.exe'
$qa = Join-Path $env:LOCALAPPDATA 'Programs\RexAppsQA'
$qaData = Join-Path $env:LOCALAPPDATA 'RexAppsQA'
$exe = Join-Path $qa 'RexApps.exe'
$registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{D967C3A1-E42C-4B44-ABBC-61B73C5E09AA}_is1'
$links = @((Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'RexApps QA.lnk'),
           (Join-Path ([Environment]::GetFolderPath('Programs')) 'RexApps QA.lnk'))
foreach ($path in (@($qa,$qaData,$registry) + $links)) {
    if (Test-Path -LiteralPath $path) { throw "Existing QA destination $path" }
}
if (!$SkipLaunch -and (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'RexApps\Keys'))) { throw 'Run launch checks in a test profile without saved keys.' }
function Invoke-TestSetup([string]$File) {
    $log = Join-Path $PSScriptRoot '..\out\Lifecycle.log'
    $process = Start-Process -FilePath $File -WindowStyle Hidden -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /LOG="' + $log + '"') -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 22 }
        throw "$File failed with exit code $($process.ExitCode)"
    }
}
function Remove-TestInstall {
    $uninstaller = Join-Path $qa 'unins000.exe'
    if (Test-Path -LiteralPath $uninstaller) { Invoke-TestSetup $uninstaller }
}
function Test-NativeWindow([string]$Target,[string]$Expected) {
    $app = Start-Process -FilePath $Target -WindowStyle Minimized -PassThru
    try {
        for ($i=0; $i -lt 80; $i++) {
            $app.Refresh()
            if ($app.HasExited) { throw 'RexApps closed during startup' }
            if ($app.MainWindowTitle -eq 'RexApps') { break }
            Start-Sleep -Milliseconds 250
        }
        if ($app.MainWindowTitle -ne 'RexApps' -or $app.Path -ne $Expected) { throw 'Missing native window' }
        $second = Start-Process -FilePath $Expected -WindowStyle Hidden -PassThru
        if (!$second.WaitForExit(12000) -or $second.ExitCode -ne 0) { throw 'Second launch did not exit successfully' }
        $app.Refresh()
        if ($app.HasExited -or !$app.Responding) { throw 'First instance not responding' }
        Write-Output "PASS native launch of $Target, second launch and responsive window"
    } finally {
        if (!$app.HasExited -and $app.Path -eq $Expected) {
            $null = $app.CloseMainWindow()
            if (!$app.WaitForExit(12000)) { throw 'RexApps did not close' }
        }
    }
}
$standalone = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\out\app\RexApps.exe')).Path
if (!$SkipLaunch) { Test-NativeWindow $standalone $standalone }
$sentinel = Join-Path $qa 'qa-unrelated.txt'
$dummyKey = Join-Path $qa 'friends.key'
$dolphin = Join-Path $qa 'Dolphin.exe.path'
try {
    Invoke-TestSetup $legacy
    Set-Content -LiteralPath $dummyKey -Value 'dummy'
    Set-Content -LiteralPath $dolphin -Value 'test'
    $shell = New-Object -ComObject WScript.Shell
    if ($shell.CreateShortcut($links[0]).TargetPath -ne (Join-Path $qa 'Start-RexApps.cmd')) { throw 'Legacy fixture missing' }
    Invoke-TestSetup $setup
    foreach ($path in @($dummyKey,$dolphin)) {
        if (!(Test-Path -LiteralPath $path)) { throw 'Upgrade removed user files' }
    }
    Write-Output 'PASS upgrade from 1.x fixture and preservation of key and Dolphin files'
    if (!(Test-Path -LiteralPath $registry)) { throw 'Missing uninstall registration' }
    foreach ($path in $links) {
        $link = $shell.CreateShortcut($path)
        if ($link.TargetPath -ne $exe -or $link.Arguments) { throw 'Unexpected shortcut target' }
    }
    $extras = @(Get-ChildItem -LiteralPath $qa | Where-Object { $_.Name -notmatch '^(RexApps\.exe|friends\.key|Dolphin\.exe\.path|unins000\.(dat|exe|msg))$' })
    if ($extras.Count -ne 0) { throw 'Unexpected installed files' }
    Write-Output "PASS registration, payload and both shortcut targets"
    if (!$SkipLaunch) { Test-NativeWindow $links[0] $exe }
    if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath $standalone).Hash) { throw 'Installed EXE differs from standalone download' }
    $downloads = New-Item -ItemType Directory -Path (Join-Path $qaData 'Downloads\fixture') -Force
    Set-Content -LiteralPath (Join-Path $downloads.FullName 'partial.tmp') -Value 'test'
    Set-Content -LiteralPath (Join-Path $qaData 'install-reports.json') -Value '[]'
    Set-Content -LiteralPath (Join-Path $qaData 'install-reports.json.new') -Value '[]'
    Set-Content -LiteralPath $sentinel -Value 'keep'
    Invoke-TestSetup $setup
    if (!(Test-Path -LiteralPath (Join-Path $qaData 'install-reports.json'))) {throw 'Reinstall deleted diagnostic history'}
    Remove-TestInstall
    foreach ($path in (@($registry,$exe,$qaData) + $links)) {
        if (Test-Path -LiteralPath $path) { throw "Uninstall left $path" }
    }
    if ((Get-Content -LiteralPath $sentinel) -ne 'keep') { throw 'Uninstall changed unrelated file' }
    if ((Get-Content -LiteralPath $dummyKey) -ne 'dummy' -or (Get-Content -LiteralPath $dolphin) -ne 'test') { throw 'Uninstall changed legacy files' }
    Remove-Item -LiteralPath $sentinel,$dummyKey,$dolphin
    [IO.Directory]::Delete($qa,$false)
    Invoke-TestSetup $setup
    Remove-TestInstall
    if (Test-Path -LiteralPath $qa) { throw 'Empty install directory left behind' }
    Write-Output 'PASS reinstall, report, cache and shortcut cleanup, unrelated file preservation and empty folder removal'
} finally {
    if (Test-Path -LiteralPath $registry) { Remove-TestInstall }
}

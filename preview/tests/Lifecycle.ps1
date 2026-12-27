# Run after Build.ps1 -TestInstall. No catalog installers or credentials are used.
$ErrorActionPreference = 'Stop'
$setup = Join-Path $PSScriptRoot '..\out\QA-Setup.exe'
$qa = Join-Path $env:LOCALAPPDATA 'Programs\RexAppsPreviewQA'
$qaData = Join-Path $env:LOCALAPPDATA 'RexAppsPreviewQA'
$exe = Join-Path $qa 'RexApps.exe'
$registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{D967C3A1-E42C-4B44-ABBC-61B73C5E09AA}_is1'
$links = @((Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'RexApps Preview QA.lnk'),
           (Join-Path ([Environment]::GetFolderPath('Programs')) 'RexApps Preview QA.lnk'))
foreach ($path in (@($qa,$qaData,$registry) + $links)) {
    if (Test-Path -LiteralPath $path) { throw "Existing QA destination $path" }
}
if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'RexAppsPreview\Keys')) { throw 'Run launch checks in a test profile without saved preview keys.' }
function Invoke-TestSetup([string]$File) {
    $process = Start-Process -FilePath $File -WindowStyle Hidden -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-' -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Setup failed with exit code $($process.ExitCode)" }
}
function Remove-TestInstall {
    $uninstaller = Join-Path $qa 'unins000.exe'
    if (Test-Path -LiteralPath $uninstaller) { Invoke-TestSetup $uninstaller }
}
$sentinel = Join-Path $qa 'qa-unrelated.txt'
try {
    Invoke-TestSetup $setup
    $shell = New-Object -ComObject WScript.Shell
    if (!(Test-Path -LiteralPath $registry)) { throw 'Missing uninstall registration' }
    foreach ($path in $links) {
        $link = $shell.CreateShortcut($path)
        if ($link.TargetPath -ne $exe -or $link.Arguments) { throw 'Unexpected shortcut target' }
    }
    $extras = @(Get-ChildItem -LiteralPath $qa | Where-Object { $_.Name -notmatch '^(RexApps\.exe|unins000\.(dat|exe|msg))$' })
    if ($extras.Count -ne 0) { throw 'Unexpected installed files' }
    Write-Output "PASS registration, payload and both shortcut targets"
    $app = Start-Process -FilePath $links[0] -WindowStyle Minimized -PassThru
    try {
        for ($i=0; $i -lt 80; $i++) {
            $app.Refresh()
            if ($app.HasExited) { throw 'Preview closed during startup' }
            if ($app.MainWindowTitle -eq 'RexApps Preview') { break }
            Start-Sleep -Milliseconds 250
        }
        if ($app.MainWindowTitle -ne 'RexApps Preview' -or $app.Path -ne $exe) { throw 'Missing native window' }
        $second = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
        if (!$second.WaitForExit(12000) -or $second.ExitCode -ne 0) { throw 'Second launch did not exit successfully' }
        $app.Refresh()
        if ($app.HasExited -or !$app.Responding) { throw 'First instance not responding' }
        Write-Output 'PASS desktop launch, second launch and responsive window'
    } finally {
        if (!$app.HasExited -and $app.Path -eq $exe) {
            $null = $app.CloseMainWindow()
            if (!$app.WaitForExit(12000)) { throw 'Preview did not close' }
        }
    }
    $downloads = New-Item -ItemType Directory -Path (Join-Path $qaData 'Downloads\fixture') -Force
    Set-Content -LiteralPath (Join-Path $downloads.FullName 'partial.tmp') -Value 'test'
    Set-Content -LiteralPath $sentinel -Value 'keep'
    Invoke-TestSetup $setup
    Remove-TestInstall
    foreach ($path in (@($registry,$exe,$qaData) + $links)) {
        if (Test-Path -LiteralPath $path) { throw "Uninstall left $path" }
    }
    if ((Get-Content -LiteralPath $sentinel) -ne 'keep') { throw 'Uninstall changed unrelated file' }
    Remove-Item -LiteralPath $sentinel
    [IO.Directory]::Delete($qa,$false)
    Invoke-TestSetup $setup
    Remove-TestInstall
    if (Test-Path -LiteralPath $qa) { throw 'Empty install directory left behind' }
    Write-Output 'PASS reinstall, cache and shortcut cleanup, unrelated file preservation and empty folder removal'
} finally {
    if (Test-Path -LiteralPath $registry) { Remove-TestInstall }
}

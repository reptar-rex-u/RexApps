param(
    [string] $DotNet = "dotnet",
    [string] $Compiler = "",
    [switch] $TestInstall
)
$ErrorActionPreference = "Stop"
$version = ([xml](Get-Content (Join-Path $PSScriptRoot "RexApps.csproj") -Raw)).Project.PropertyGroup.Version
$project = Join-Path $PSScriptRoot 'RexApps.csproj'
$art = Join-Path $PSScriptRoot 'Art'
if (!$Compiler) {
    $Compiler = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "$env:USERPROFILE\AppData\Local\Programs\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$Compiler) { throw 'Provide the path to Inno Setup 6.7 or newer using -Compiler.' }
foreach ($image in 'rexapps.ico','wizard-large.png','wizard-small.png') {
    if (!(Test-Path -LiteralPath (Join-Path $art $image))) { throw "Missing installer artwork $image. See desktop/README.md." }
}
$bundle = Join-Path $PSScriptRoot 'out\app'
& $DotNet restore $project --locked-mode
if ($LASTEXITCODE) { throw 'Restore failed.' }
& $DotNet publish $project -c Release --no-restore -o $bundle
if ($LASTEXITCODE) { throw 'Publish failed.' }
$files = @(Get-ChildItem -LiteralPath $bundle -Force)
if ($files.Length -ne 1 -or $files[0].Name -ne 'RexApps.exe') { throw 'Unexpected publish output. The only allowed payload is RexApps.exe.' }
$options = @('/Q', "/DVersion=$version")
if ($TestInstall) {
    & $Compiler '/Q' (Join-Path $PSScriptRoot 'tests\LegacyQA.iss')
    if ($LASTEXITCODE) { throw 'Legacy QA fixture compile failed.' }
    $options += '/DTestInstall'
}
& $Compiler @options (Join-Path $PSScriptRoot "Setup.iss")
if ($LASTEXITCODE) { throw 'Setup compile failed.' }
if (!$TestInstall) {
    $dist = Join-Path $PSScriptRoot '..\dist'
    [void][IO.Directory]::CreateDirectory($dist)
    Copy-Item -LiteralPath (Join-Path $bundle 'RexApps.exe') -Destination $dist -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "out\RexApps-Setup-$version.exe") -Destination $dist -Force
}

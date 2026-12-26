# Builds dist\RexApps-Setup-<version>.exe from $HubVersion. Does not pack keys.
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$ps1 = Get-Content -LiteralPath (Join-Path $Root "Start-RexApps.ps1") -Raw
if ($ps1 -notmatch '\$HubVersion\s*=\s*"([^"]+)"') { throw "Start-RexApps.ps1 is missing `$HubVersion." }
$version = $Matches[1]
$iscc = @(
  "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
  "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 is not installed. Install it, then run this script again." }
$installerDir = Join-Path $Root "installer"
$iconPng = Join-Path $Root "web\rexdesk.png"
if (-not (Test-Path -LiteralPath $iconPng)) { throw "web\rexdesk.png is missing, so Setup cannot match the app theme." }
Add-Type -AssemblyName System.Drawing
function New-ThemeBitmap([int]$Width, [int]$Height, [string]$Path) {
  $bmp = New-Object System.Drawing.Bitmap $Width, $Height
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.Clear([System.Drawing.Color]::FromArgb(255, 16, 19, 27))
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $logo = [System.Drawing.Image]::FromFile($iconPng)
  $side = [Math]::Min($Width, $Height) - 16
  if ($side -lt 16) { $side = [Math]::Min($Width, $Height) }
  $x = [int](($Width - $side) / 2)
  $y = [int](($Height - $side) / 2)
  $g.DrawImage($logo, $x, $y, $side, $side)
  $logo.Dispose(); $g.Dispose()
  $theme = [System.Drawing.Color]::FromArgb(255, 16, 19, 27)
  for ($py = 0; $py -lt $Height; $py++) {
    for ($px = 0; $px -lt $Width; $px++) {
      $c = $bmp.GetPixel($px, $py)
      $bright = ($c.R + $c.G + $c.B) / 3
      if ($bright -lt 32 -and $c.B -lt 48) { $bmp.SetPixel($px, $py, $theme) }
    }
  }
  $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
}
function New-ThemeIcon([string]$Path) {
  $sizes = @(16, 32, 48, 256)
  $pngs = @()
  foreach ($size in $sizes) {
    $tmp = Join-Path $env:TEMP ("rexapps-icon-" + $size + ".png")
    New-ThemeBitmap $size $size $tmp
    $pngs += ,([IO.File]::ReadAllBytes($tmp))
    Remove-Item -LiteralPath $tmp -Force
  }
  $stream = [IO.File]::Create($Path)
  $writer = New-Object IO.BinaryWriter $stream
  $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
  $offset = 6 + (16 * $sizes.Count)
  for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$pngs[$i].Length)
    $writer.Write([uint32]$offset)
    $offset += $pngs[$i].Length
  }
  foreach ($png in $pngs) { $writer.Write($png) }
  $writer.Dispose(); $stream.Dispose()
}
New-ThemeBitmap 164 314 (Join-Path $installerDir "wizard-large.png")
New-ThemeBitmap 138 140 (Join-Path $installerDir "wizard-small.png")
New-ThemeIcon (Join-Path $installerDir "rexapps.ico")
$dist = Join-Path $Root "dist"
New-Item -ItemType Directory -Force -Path $dist | Out-Null
& $iscc "/DMyAppVersion=$version" (Join-Path $Root "installer\RexApps.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }
$setup = Join-Path $dist "RexApps-Setup-$version.exe"
if (-not (Test-Path -LiteralPath $setup)) { throw "The setup file was not created." }
$zip = Join-Path $dist "RexApps-$version.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
$stage = Join-Path $env:TEMP "RexApps-zip-$version"
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
foreach ($name in @("Start-RexApps.cmd", "Start-RexApps.ps1", "README.md", "PATH-MAP.md", "Build-RexAppsSetup.ps1")) {
  Copy-Item -LiteralPath (Join-Path $Root $name) -Destination (Join-Path $stage $name)
}
Copy-Item -LiteralPath (Join-Path $Root "web") -Destination (Join-Path $stage "web") -Recurse
Copy-Item -LiteralPath (Join-Path $Root "installer") -Destination (Join-Path $stage "installer") -Recurse
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip
Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host "Built $setup"
Write-Host "Built $zip"

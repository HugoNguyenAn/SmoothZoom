$ErrorActionPreference = "Stop"
$uiDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $uiDir
$csc = (Get-ChildItem 'C:\Windows\Microsoft.NET\Framework64\v4.0*\csc.exe' | Select-Object -First 1).FullName
if (-not $csc) { throw "csc.exe not found" }

Write-Host "Using compiler: $csc"

$fwDir = Split-Path -Parent $csc
$wpfDir = Join-Path $fwDir "WPF"

$refPC = "/reference:$(Join-Path $wpfDir 'PresentationCore.dll')"
$refPF = "/reference:$(Join-Path $wpfDir 'PresentationFramework.dll')"
$refWB = "/reference:$(Join-Path $wpfDir 'WindowsBase.dll')"
$refWFI = "/reference:$(Join-Path $wpfDir 'WindowsFormsIntegration.dll')"

$appOut = Join-Path $rootDir "SmoothZoom.exe"
$manifest = Join-Path $uiDir "app.manifest"
$icoOn = Join-Path $uiDir "SmoothZoom.ico"
$icoOff = Join-Path $uiDir "SmoothZoomOff.ico"

& $csc /nologo /target:winexe /optimize+ `
    /win32manifest:$manifest `
    /win32icon:$icoOn `
    /resource:"$icoOn,SmoothZoom.ico" `
    /resource:"$icoOff,SmoothZoomOff.ico" `
    /out:$appOut `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    /reference:System.Web.Extensions.dll `
    /reference:System.Xaml.dll `
    $refPC `
    $refPF `
    $refWB `
    $refWFI `
    (Join-Path $uiDir "ModernTheme.cs") `
    (Join-Path $uiDir "SmoothZoomConfig.cs") `
    (Join-Path $uiDir "EngineClient.cs") `
    (Join-Path $uiDir "MainWindow.cs") `
    (Join-Path $uiDir "TrayApp.cs") `
    (Join-Path $uiDir "Program.cs")

if ($LASTEXITCODE -ne 0) { throw "SmoothZoom.exe build failed" }
Write-Host "Built: $appOut ($( (Get-Item $appOut).Length ) bytes)"

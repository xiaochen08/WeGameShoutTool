param(
  [string]$VersionTag = "v6.36"
)
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = $null
if (Test-Path $vswhere) {
  $csc = & $vswhere -latest -requires Microsoft.Component.MSBuild -find "MSBuild\Current\Bin\Roslyn\csc.exe" | Select-Object -First 1
}
if (-not $csc -or -not (Test-Path $csc)) {
  $fallbackCsc = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
  if (Test-Path $fallbackCsc) { $csc = $fallbackCsc }
  else { throw "Roslyn csc.exe not found. Please install Visual Studio or Build Tools." }
}

$wpf = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\WPF"
$wv2 = Join-Path $root "lib\webview2"
$rt = Join-Path $root "lib\runtime"
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$outExe = Join-Path $dist "WAGAME喊话自定义工具-$VersionTag.exe"
$sources = Get-ChildItem -Recurse (Join-Path $root "src") -Filter "*.cs" | Select-Object -ExpandProperty FullName

# Validate version tag matches source ToolCompatibility.ToolVersion
$detectorSrc = Get-Content -Raw -Encoding UTF8 (Join-Path $root "src\WeGameDetector.cs")
if ($detectorSrc -match 'public const string ToolVersion = "([^"]+)";') {
  $srcVer = $Matches[1]
  $expectedTag = "v$srcVer"
  if ($VersionTag -ne $expectedTag) {
    throw "VersionTag mismatch: requested '$VersionTag' but ToolCompatibility.ToolVersion is '$srcVer' (expected '$expectedTag')."
  }
}

& $csc /nologo /target:winexe /platform:x64 /optimize+ `
  /win32icon:"$root\assets\app.ico" `
  /out:$outExe `
  /resource:"$root\webui\index.html,WeGameShoutTool.webui.index.html" `
  /resource:"$root\data\idioms.protected.bin,WeGameShoutTool.data.idioms.bin" `
  /resource:"$root\assets\app.ico,WeGameShoutTool.assets.app.ico" `
  /resource:"$wv2\WebView2Loader.dll,WeGameShoutTool.native.WebView2Loader.dll" `
  /resource:"$wv2\Microsoft.Web.WebView2.Core.dll,WeGameShoutTool.lib.Microsoft.Web.WebView2.Core.dll" `
  /resource:"$wv2\Microsoft.Web.WebView2.Wpf.dll,WeGameShoutTool.lib.Microsoft.Web.WebView2.Wpf.dll" `
  /resource:"$root\data\safety-rules.v1.json,WeGameShoutTool.data.safety-rules.v1.json" `
  /resource:"$root\data\templates.v5.json,WeGameShoutTool.data.templates.v5.json" `
  /resource:"$rt\7z.exe,WeGameShoutTool.runtime.7z.exe" `
  /resource:"$rt\7z.dll,WeGameShoutTool.runtime.7z.dll" `
  /resource:"$rt\MicrosoftEdgeWebView2Setup.exe,WeGameShoutTool.runtime.MicrosoftEdgeWebView2Setup.exe" `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /r:System.Web.dll /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.Xaml.dll `
  /r:"$wpf\PresentationFramework.dll" /r:"$wpf\PresentationCore.dll" /r:"$wpf\WindowsBase.dll" `
  /r:"$wv2\Microsoft.Web.WebView2.Core.dll" /r:"$wv2\Microsoft.Web.WebView2.Wpf.dll" `
  $sources

if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }
Write-Host "Standalone build complete: $outExe ($((Get-Item $outExe).Length) bytes)"

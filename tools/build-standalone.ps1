param(
  [string]$VersionTag = "v6.33"
)
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$csc = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$wv2 = Join-Path $root "lib\webview2"
$rt = Join-Path $root "lib\runtime"
$outExe = Join-Path $root "dist\WAGAME喊话自定义工具-$VersionTag.exe"
$sources = Get-ChildItem -Recurse (Join-Path $root "src") -Filter "*.cs" | Select-Object -ExpandProperty FullName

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

param([string]$Dependencies = (Join-Path $PSScriptRoot '..\keybox-deps'), [string]$BuildFolder = (Join-Path $PSScriptRoot '..\keybox-build'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$webView = Join-Path $Dependencies 'webview2'
$crypto = Join-Path $Dependencies 'bouncycastle'
$assetFolder = Join-Path $BuildFolder 'app'
$licenseFolder = Join-Path $BuildFolder 'licenses'
New-Item -Path $BuildFolder,$assetFolder,$licenseFolder -ItemType Directory -Force | Out-Null
$buildPath = (Resolve-Path -LiteralPath $BuildFolder).Path
$assemblies = @(
    (Join-Path $webView 'lib\net462\Microsoft.Web.WebView2.Core.dll'),
    (Join-Path $webView 'lib\net462\Microsoft.Web.WebView2.WinForms.dll'),
    (Join-Path $crypto 'lib\net461\BouncyCastle.Cryptography.dll')
)
$references = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Security.dll','System.Web.Extensions.dll') | ForEach-Object { Join-Path $framework $_ }
$compilerOptions = @('/nologo','/utf8output','/codepage:65001','/target:winexe','/platform:x64','/optimize+',('/win32manifest:'+(Join-Path $PSScriptRoot 'app.manifest')),('/win32icon:'+(Join-Path $PSScriptRoot 'app-icon.ico')),('/out:'+(Join-Path $buildPath 'An-Book.exe')))
$compilerOptions += ($references + $assemblies) | ForEach-Object { '/reference:' + $_ }
& (Join-Path $framework 'csc.exe') @compilerOptions (Join-Path $PSScriptRoot 'App.cs') (Join-Path $PSScriptRoot 'Vault.cs') (Join-Path $PSScriptRoot 'TrayMenu.cs')
if ($LASTEXITCODE -ne 0) { throw '编译失败。' }
foreach ($item in $assemblies) { Copy-Item -LiteralPath $item -Destination $buildPath }
Copy-Item -LiteralPath (Join-Path $webView 'runtimes\win-x64\native\WebView2Loader.dll') -Destination $buildPath
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'vault.html') -Destination (Join-Path $assetFolder 'index.html')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'app-icon.png') -Destination $assetFolder
Copy-Item -LiteralPath (Join-Path $Dependencies 'lucide-local.js') -Destination (Join-Path $assetFolder 'lucide.js')
Copy-Item -LiteralPath (Join-Path $Dependencies 'lucide-license.txt') -Destination (Join-Path $licenseFolder 'Lucide.txt')
Copy-Item -LiteralPath (Join-Path $webView 'LICENSE.txt') -Destination (Join-Path $licenseFolder 'WebView2-license.txt')
Copy-Item -LiteralPath (Join-Path $webView 'NOTICE.txt') -Destination (Join-Path $licenseFolder 'WebView2-notice.txt')
Copy-Item -LiteralPath (Join-Path $crypto 'LICENSE.md') -Destination (Join-Path $licenseFolder 'BouncyCastle.md')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination (Join-Path $buildPath '使用说明.md')
Write-Output $buildPath

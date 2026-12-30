$ErrorActionPreference = 'Stop'
$build = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\keybox-build')).Path
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$references = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Security.dll','System.Web.Extensions.dll') | ForEach-Object { Join-Path $framework $_ }
$libraries = @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','BouncyCastle.Cryptography.dll') | ForEach-Object { Join-Path $build $_ }
$binary = Join-Path $build 'TestVault.exe'
$options = @('/nologo','/utf8output','/codepage:65001','/target:exe','/platform:x64','/main:Keybox.TestVault',('/win32icon:'+(Join-Path $PSScriptRoot 'app-icon.ico')),('/out:'+$binary))
$options += ($references + $libraries) | ForEach-Object { '/reference:' + $_ }
& (Join-Path $framework 'csc.exe') @options (Join-Path $PSScriptRoot 'App.cs') (Join-Path $PSScriptRoot 'Vault.cs') (Join-Path $PSScriptRoot 'TrayMenu.cs') (Join-Path $PSScriptRoot 'TestVault.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
$data = Join-Path $PSScriptRoot ('..\keybox-check\core-' + [Guid]::NewGuid().ToString('N'))
& $binary $data
if ($LASTEXITCODE -ne 0) { throw 'Test executable failed' }

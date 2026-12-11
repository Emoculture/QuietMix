param([Parameter(Mandatory=$true)][string]$SdkPath)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot; $src=Join-Path $root 'src'
$sdk=(Resolve-Path -LiteralPath $SdkPath).Path
$csc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$core=Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.Core.dll'
$forms=Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.WinForms.dll'
$loader=Join-Path $sdk 'runtimes\win-x64\native\WebView2Loader.dll'
$out=Join-Path $root 'dist'
New-Item -Path $out -ItemType Directory -Force | Out-Null
$a=@('/nologo','/utf8output','/optimize+','/platform:x64','/target:winexe',"/out:$out\QuietMix.exe", "/reference:$core", "/reference:$forms", '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Core.dll', '/reference:System.Web.Extensions.dll', '/reference:System.IO.Compression.dll', '/reference:System.Runtime.Serialization.dll', '/reference:System.Xml.dll', "/resource:$core", "/resource:$forms", "/resource:$loader", "/resource:$src\quietmix.html", "/resource:$src\QuietMix-Icon.png", "/resource:$root\third-party\LiquidGlass-LICENSE.txt", "/resource:$root\third-party\BilalGursen-LiquidGlass-LICENSE.txt", "/resource:$src\QuietMix.ico", "/win32icon:$src\QuietMix.ico", "$src\QuietMix.cs", "$src\WebHost.cs", "$src\Update.cs")
& $csc @a
if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
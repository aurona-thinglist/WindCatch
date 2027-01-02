$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$staging = Join-Path $env:TEMP 'windcatch-build'
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory $staging | Out-Null
Copy-Item (Join-Path $here 'src') (Join-Path $staging 'src') -Recurse
Copy-Item (Join-Path $here 'assets') (Join-Path $staging 'assets') -Recurse
Copy-Item (Join-Path $here 'app.manifest') (Join-Path $staging 'app.manifest')

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fx = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$sources = @(Get-ChildItem (Join-Path $staging 'src') -Filter *.cs | ForEach-Object { $_.FullName })
$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/utf8output',
    ('/out:' + (Join-Path $staging 'WindCatch.exe')),
    ('/win32manifest:' + (Join-Path $staging 'app.manifest')),
    ('/win32icon:' + (Join-Path $staging 'assets\app.ico')),
    ('/resource:' + (Join-Path $staging 'assets\app.ico') + ',app.ico'),
    ('/r:' + (Join-Path $fx 'WPF\PresentationFramework.dll')),
    ('/r:' + (Join-Path $fx 'WPF\PresentationCore.dll')),
    ('/r:' + (Join-Path $fx 'WPF\WindowsBase.dll')),
    ('/r:' + (Join-Path $fx 'System.Xaml.dll')),
    ('/r:' + (Join-Path $fx 'System.dll')),
    ('/r:' + (Join-Path $fx 'System.Core.dll')),
    ('/r:' + (Join-Path $fx 'System.Net.Http.dll')),
    ('/r:' + (Join-Path $fx 'System.Web.Extensions.dll')),
    ('/r:' + (Join-Path $fx 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fx 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fx 'System.Security.dll')),
    ('/r:' + (Join-Path $here 'libs\QRCoder.dll'))
) + $sources
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw ('csc failed with exit code ' + $LASTEXITCODE) }
Copy-Item (Join-Path $staging 'WindCatch.exe') (Join-Path $here 'WindCatch.exe') -Force
Copy-Item (Join-Path $here 'libs\QRCoder.dll') (Join-Path $here 'QRCoder.dll') -Force
Write-Host ('Built ' + (Join-Path $here 'WindCatch.exe'))

param(
    [switch]$SkipAppBuild,
    [string]$PortableZip = '',
    [switch]$Sign,
    [string]$SignSubject = 'CN=极光'
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$workspace = Split-Path -Parent $here
$dist = Join-Path $workspace 'dist'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fx = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$staging = Join-Path $env:TEMP 'windcatch-setup-build'

if (-not $SkipAppBuild) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'build.ps1') | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw ('app build failed: ' + $LASTEXITCODE)
    }
}

$mainSource = [IO.File]::ReadAllText((Join-Path $here 'src\MainWindow.cs'), [Text.Encoding]::UTF8)
$coreSource = [IO.File]::ReadAllText((Join-Path $here 'installer\InstallerCore.cs'), [Text.Encoding]::UTF8)
$appVersion = [regex]::Match($mainSource, 'AppVersion\s*=\s*"([^"]+)"').Groups[1].Value
$setupVersion = [regex]::Match($coreSource, 'public const string Version\s*=\s*"([^"]+)"').Groups[1].Value
if ([string]::IsNullOrEmpty($appVersion)) {
    throw 'cannot read AppVersion from src\MainWindow.cs'
}
if ($appVersion -ne $setupVersion) {
    throw ('version mismatch: app ' + $appVersion + ', setup ' + $setupVersion)
}

$signingCert = $null
if ($Sign -and -not [string]::IsNullOrEmpty($SignSubject)) {
    $signingCert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -eq $SignSubject } |
        Sort-Object NotAfter -Descending |
        Select-Object -First 1
    if ($signingCert -eq $null) {
        Write-Warning ('No code-signing certificate found for ' + $SignSubject + '; outputs will be unsigned.')
    }
}
function Sign-FileIfPossible([string]$path) {
    if ($signingCert -eq $null) {
        return
    }
    $sig = Set-AuthenticodeSignature -FilePath $path -Certificate $signingCert -HashAlgorithm SHA256
    Write-Host ('Signed ' + (Split-Path -Leaf $path) + ': ' + $sig.Status + ' - ' + $sig.StatusMessage)
}
Sign-FileIfPossible (Join-Path $here 'WindCatch.exe')

if ([string]::IsNullOrEmpty($PortableZip)) {
    $PortableZip = Join-Path $dist ('WindCatch-' + $appVersion + '-win64.zip')
}
if (-not (Test-Path -LiteralPath $PortableZip)) {
    throw ('portable zip not found: ' + $PortableZip)
}

if (Test-Path -LiteralPath $staging) {
    Remove-Item -LiteralPath $staging -Recurse -Force
}
New-Item -ItemType Directory -Path $staging | Out-Null
$sourceDir = Join-Path $staging 'source'
New-Item -ItemType Directory -Path $sourceDir | Out-Null

& tar.exe -xf $PortableZip -C $sourceDir
if ($LASTEXITCODE -ne 0) {
    throw ('extract portable zip failed: ' + $LASTEXITCODE)
}
$pkgDir = Join-Path $sourceDir 'WindCatch'
if (-not (Test-Path -LiteralPath $pkgDir)) {
    throw 'portable zip does not contain WindCatch\'
}
$privateSettings = @(Get-ChildItem -LiteralPath $pkgDir -Recurse -File -Force | Where-Object { $_.Name -ieq 'settings.txt' })
if ($privateSettings.Count -gt 0) {
    throw ('refusing to package private settings: ' + (($privateSettings | ForEach-Object { $_.FullName }) -join ', '))
}

Copy-Item -LiteralPath (Join-Path $here 'WindCatch.exe') -Destination (Join-Path $pkgDir 'WindCatch.exe') -Force
Copy-Item -LiteralPath (Join-Path $here 'PACKAGE-README.txt') -Destination (Join-Path $pkgDir 'README.txt') -Force
Copy-Item -LiteralPath (Join-Path $here 'CHANGELOG.txt') -Destination (Join-Path $pkgDir '更新日志.txt') -Force

# Rebuild the portable zip with the current app exe and the changelog.
if (Test-Path -LiteralPath $PortableZip) {
    Remove-Item -LiteralPath $PortableZip -Force
}
& tar.exe -a -cf $PortableZip -C $sourceDir WindCatch
if ($LASTEXITCODE -ne 0) {
    throw ('portable repack failed: ' + $LASTEXITCODE)
}

# Payload entries are at the zip root, ready to be extracted into the install dir.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$payloadZip = Join-Path $staging 'payload.zip'
if (Test-Path -LiteralPath $payloadZip) {
    Remove-Item -LiteralPath $payloadZip -Force
}
[System.IO.Compression.ZipFile]::CreateFromDirectory($pkgDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Copy-Item -LiteralPath (Join-Path $here 'installer') -Destination (Join-Path $staging 'installer') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $here 'assets') -Destination (Join-Path $staging 'assets') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $here 'app.manifest') -Destination (Join-Path $staging 'app.manifest') -Force
Copy-Item -LiteralPath (Join-Path $here 'CHANGELOG.txt') -Destination (Join-Path $staging 'changelog.txt') -Force

$icon = Join-Path $staging 'assets\app.ico'
$manifest = Join-Path $staging 'installer\admin.manifest'
$uninstaller = Join-Path $staging 'Uninstall.exe'
$setupExe = Join-Path $staging 'WindCatch-Setup.exe'

$uninstallArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/utf8output',
    ('/out:' + $uninstaller),
    ('/win32icon:' + $icon),
    ('/win32manifest:' + $manifest),
    ('/r:' + (Join-Path $fx 'System.dll')),
    ('/r:' + (Join-Path $fx 'System.Core.dll')),
    ('/r:' + (Join-Path $fx 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fx 'Microsoft.CSharp.dll')),
    ('/r:' + (Join-Path $fx 'System.IO.Compression.dll')),
    ('/r:' + (Join-Path $fx 'System.IO.Compression.FileSystem.dll')),
    'installer\InstallerCore.cs', 'installer\UninstallProgram.cs'
)

$setupArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/utf8output',
    ('/out:' + $setupExe),
    ('/win32icon:' + $icon),
    ('/win32manifest:' + $manifest),
    ('/resource:' + $icon + ',app.ico'),
    ('/resource:' + $payloadZip + ',payload.zip'),
    ('/resource:' + (Join-Path $staging 'changelog.txt') + ',changelog.txt'),
    ('/resource:' + $uninstaller + ',Uninstall.exe'),
    ('/r:' + (Join-Path $fx 'WPF\PresentationFramework.dll')),
    ('/r:' + (Join-Path $fx 'WPF\PresentationCore.dll')),
    ('/r:' + (Join-Path $fx 'WPF\WindowsBase.dll')),
    ('/r:' + (Join-Path $fx 'System.Xaml.dll')),
    ('/r:' + (Join-Path $fx 'System.dll')),
    ('/r:' + (Join-Path $fx 'System.Core.dll')),
    ('/r:' + (Join-Path $fx 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fx 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fx 'Microsoft.CSharp.dll')),
    ('/r:' + (Join-Path $fx 'System.IO.Compression.dll')),
    ('/r:' + (Join-Path $fx 'System.IO.Compression.FileSystem.dll')),
    'installer\InstallerCore.cs', 'installer\InstallerWindow.cs', 'installer\InstallerProgram.cs'
)

Push-Location $staging
try {
    & $csc @uninstallArgs
    if ($LASTEXITCODE -ne 0) {
        throw ('uninstaller build failed: ' + $LASTEXITCODE)
    }
    Sign-FileIfPossible $uninstaller
    & $csc @setupArgs
    if ($LASTEXITCODE -ne 0) {
        throw ('installer build failed: ' + $LASTEXITCODE)
    }
}
finally {
    Pop-Location
}

if (-not (Test-Path -LiteralPath $setupExe)) {
    throw 'installer exe was not produced'
}
$setupOut = Join-Path $dist ('WindCatch-' + $appVersion + '-Setup.exe')
Copy-Item -LiteralPath $setupExe -Destination $setupOut -Force
Copy-Item -LiteralPath (Join-Path $here 'CHANGELOG.txt') -Destination (Join-Path $dist '更新日志.txt') -Force
Sign-FileIfPossible $setupOut

Write-Host ('Setup: ' + $setupOut + ' (' + (Get-Item -LiteralPath $setupOut).Length + ' bytes)')
Write-Host ('SHA256: ' + (Get-FileHash -LiteralPath $setupOut -Algorithm SHA256).Hash.ToLower())
Write-Host ('Portable: ' + $PortableZip + ' (' + (Get-Item -LiteralPath $PortableZip).Length + ' bytes)')
Write-Host ('Uninstaller: ' + $uninstaller + ' (' + (Get-Item -LiteralPath $uninstaller).Length + ' bytes)')

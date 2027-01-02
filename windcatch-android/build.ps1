# WindCatch Android - manual APK build (aapt2 + javac + d8 + zipalign + apksigner)
$ErrorActionPreference = 'Continue'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sdk = Join-Path (Split-Path -Parent $root) 'app147\sdk'
$bt = Join-Path $sdk 'build-tools\34.0.0'
$platformJar = Join-Path $sdk 'platforms\android-35\android.jar'
$d8Jar = Join-Path $bt 'lib\d8.jar'
$apksignerJar = Join-Path $bt 'lib\apksigner.jar'
$javaHome = 'C:\Program Files\Microsoft\jdk-17.0.16.8-hotspot'
$java = Join-Path $javaHome 'bin\java.exe'
$javac = Join-Path $javaHome 'bin\javac.exe'
$jar = Join-Path $javaHome 'bin\jar.exe'
$keytool = Join-Path $javaHome 'bin\keytool.exe'
$python = 'C:\Users\84153\.dsh\dsh-runtimes\dsh-next-primary-runtime\dependencies\python\python.exe'
$work = 'C:\windcatch_android_build'
$ks = Join-Path $root 'keystore\release.jks'
$ksPass = $env:WINDCATCH_KS_PASS
if (-not $ksPass) { throw 'set WINDCATCH_KS_PASS first' }

if (-not (Test-Path $javac)) { throw "missing JDK: $javaHome" }
if (-not (Test-Path $platformJar)) { throw "missing android.jar: $platformJar" }
if (-not (Test-Path (Join-Path $bt 'aapt2.exe'))) { throw "missing build-tools: $bt" }

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force -Path $work, (Join-Path $work 'tools'), (Join-Path $work 'gen'), (Join-Path $work 'classes'), (Join-Path $work 'dex'), (Join-Path $work 'out') | Out-Null

Copy-Item (Join-Path $root 'app') (Join-Path $work 'app') -Recurse -Force
Copy-Item (Join-Path $bt 'aapt2.exe') (Join-Path $work 'tools\aapt2.exe') -Force
Copy-Item (Join-Path $bt 'zipalign.exe') (Join-Path $work 'tools\zipalign.exe') -Force
Copy-Item $platformJar (Join-Path $work 'android.jar') -Force
$aapt2 = Join-Path $work 'tools\aapt2.exe'
$zipalign = Join-Path $work 'tools\zipalign.exe'
$platformJar = Join-Path $work 'android.jar'

$libs = Join-Path $root 'libs'
$jars = @(Get-ChildItem $libs -Filter '*.jar' | ForEach-Object { $_.FullName })
$classPath = @($platformJar) + $jars

Write-Host '[1/9] aapt2 compile'
& $aapt2 compile --dir (Join-Path $work 'app\res') -o (Join-Path $work 'res.zip')
if ($LASTEXITCODE -ne 0) { throw 'aapt2 compile failed' }

Write-Host '[2/9] aapt2 link'
& $aapt2 link -o (Join-Path $work 'base.apk') -I $platformJar --manifest (Join-Path $work 'app\AndroidManifest.xml') --java (Join-Path $work 'gen') --min-sdk-version 24 --target-sdk-version 34 --extra-packages com.yausername.youtubedl_android (Join-Path $work 'res.zip')
if ($LASTEXITCODE -ne 0) { throw 'aapt2 link failed' }

Write-Host '[3/9] javac'
$sources = @()
$sources += Get-ChildItem (Join-Path $work 'app\src') -Recurse -Filter *.java | ForEach-Object { $_.FullName }
$sources += Get-ChildItem (Join-Path $work 'gen') -Recurse -Filter *.java | ForEach-Object { $_.FullName }
$javacLog = Join-Path $work 'javac.log'
& $javac -encoding UTF-8 -source 8 -target 8 -Xlint:-options -nowarn -cp ($classPath -join ';') -d (Join-Path $work 'classes') $sources 2> $javacLog
if ($LASTEXITCODE -ne 0) { Get-Content $javacLog; throw 'javac failed' }

Write-Host '[4/9] classes jar'
& $jar cf (Join-Path $work 'classes.jar') -C (Join-Path $work 'classes') .
if ($LASTEXITCODE -ne 0) { throw 'jar failed' }

Write-Host '[5/9] d8'
$dexInputs = @((Join-Path $work 'classes.jar')) + $jars
& $java -Xmx2048M -Xss1m -cp $d8Jar com.android.tools.r8.D8 --min-api 24 --lib $platformJar --output (Join-Path $work 'dex') @dexInputs
if ($LASTEXITCODE -ne 0) { throw 'd8 failed' }
if (-not (Test-Path (Join-Path $work 'dex\classes.dex'))) { throw 'classes.dex not produced' }

Write-Host '[6/9] package apk'
& $python (Join-Path $root 'tools\add_apk_files.py') (Join-Path $work 'base.apk') (Join-Path $work 'dex') (Join-Path $root 'libs') (Join-Path $work 'unsigned.apk')
if ($LASTEXITCODE -ne 0) { throw 'packaging failed' }

Write-Host '[7/9] zipalign'
& $zipalign -f -p 4 (Join-Path $work 'unsigned.apk') (Join-Path $work 'aligned.apk')
if ($LASTEXITCODE -ne 0) { throw 'zipalign failed' }

Write-Host '[8/9] signing key'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $ks) | Out-Null
if (-not (Test-Path $ks)) {
    & $keytool -genkeypair -keystore $ks -storetype PKCS12 -storepass $ksPass -keypass $ksPass -alias windcatch -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=WindCatch, OU=Jiguang, O=Jiguang, C=CN' -noprompt
    if ($LASTEXITCODE -ne 0) { throw 'keytool failed' }
}

Write-Host '[9/9] apksigner'
$signed = Join-Path $work 'out\WindCatch-Android-1.7.5.apk'
& $java -Xmx1024M -Xss1m -jar $apksignerJar sign --ks $ks --ks-key-alias windcatch --ks-pass "pass:$ksPass" --key-pass "pass:$ksPass" --out $signed (Join-Path $work 'aligned.apk')
if ($LASTEXITCODE -ne 0) { throw 'apksigner sign failed' }
& $java -Xmx1024M -Xss1m -jar $apksignerJar verify --verbose --print-certs $signed
if ($LASTEXITCODE -ne 0) { throw 'apksigner verify failed' }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$final = Join-Path $dist 'WindCatch-Android-1.7.5.apk'
Copy-Item $signed $final -Force
Write-Host ''
Write-Host "APK: $final ($([math]::Round((Get-Item $final).Length / 1024.0, 1)) KB)"

param(
    [switch]$Apk,
    [switch]$Install,
    [switch]$Run,
    [string]$Device = '',
    [switch]$RemoteApk,
    [switch]$InstallRemote,
    [string]$RemoteDevice = ''
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
if ([string]::IsNullOrEmpty($Root)) { $Root = (Get-Location).Path }

$IndexSrc = Join-Path $Root 'index.html'
$IndexAsset = Join-Path $Root 'android\app\src\main\assets\index.html'
$UiSrc = Join-Path $Root 'ui'
$UiAsset = Join-Path $Root 'android\app\src\main\assets\ui'
$ChromeExtJs = Join-Path $Root 'chrome-extension-gemini\content.js'
$RemoteAppJs = Join-Path $Root 'android-remote\app\src\main\assets\app.js'
$SrcDir = Join-Path $Root 'src'
$ExeOut = Join-Path $Root 'Mando.exe'
$IconPath = Join-Path $Root 'mando.ico'
$Csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

Write-Host '[1/4] Validando JavaScript en ui\*.js, extensión, Remote e index.html...' -ForegroundColor Cyan
if (Test-Path $UiSrc) {
    $JsFiles = Get-ChildItem -Path $UiSrc -Filter '*.js' | Sort-Object Name
    foreach ($jf in $JsFiles) {
        node --check $jf.FullName
        if ($LASTEXITCODE -ne 0) { throw "Error de sintaxis JS en $($jf.Name)" }
    }
}
if (Test-Path $ChromeExtJs) {
    node --check $ChromeExtJs
    if ($LASTEXITCODE -ne 0) { throw 'Error de sintaxis JS en chrome-extension-gemini\content.js' }
}
if (Test-Path $RemoteAppJs) {
    node --check $RemoteAppJs
    if ($LASTEXITCODE -ne 0) { throw 'Error de sintaxis JS en android-remote\app\src\main\assets\app.js' }
}
$TmpJs = Join-Path ([System.IO.Path]::GetTempPath()) ("mando_check_js_{0}.js" -f $PID)
try {
    node -e "const fs=require('fs'),h=fs.readFileSync(process.argv[1],'utf8'),m=[...h.matchAll(/<script[^>]*>([\s\S]*?)<\/script>/gi)].filter(x=>x[1].trim().length>0);fs.writeFileSync(process.argv[2],m.map(x=>x[1]).join('\n;\n'));" $IndexSrc $TmpJs
    if ($LASTEXITCODE -ne 0) { throw 'Error extrayendo script de index.html' }
    if ((Test-Path $TmpJs) -and ((Get-Item $TmpJs).Length -gt 0)) {
        node --check $TmpJs
        if ($LASTEXITCODE -ne 0) { throw 'Error de sintaxis JS en index.html' }
    }
}
finally {
    Remove-Item -Force -ErrorAction SilentlyContinue $TmpJs
}

function Sync-AssetFileIfChanged {
    param(
        [Parameter(Mandatory = $true)][string]$Src,
        [Parameter(Mandatory = $true)][string]$Dst
    )
    if (Test-Path -LiteralPath $Dst -PathType Leaf) {
        $srcLen = (Get-Item -LiteralPath $Src).Length
        $dstLen = (Get-Item -LiteralPath $Dst).Length
        if ($srcLen -eq $dstLen) {
            $srcHash = (Get-FileHash -LiteralPath $Src -Algorithm SHA256).Hash
            $dstHash = (Get-FileHash -LiteralPath $Dst -Algorithm SHA256).Hash
            if ($srcHash -eq $dstHash) {
                return $false
            }
        }
    }
    $dstDir = Split-Path -Parent $Dst
    if (-not [string]::IsNullOrEmpty($dstDir) -and -not (Test-Path -LiteralPath $dstDir)) {
        New-Item -ItemType Directory -Force -Path $dstDir | Out-Null
    }
    Copy-Item -Force -LiteralPath $Src -Destination $Dst
    return $true
}

Write-Host '[2/4] Sincronizando index.html y ui\* hacia Android assets (incremental)...' -ForegroundColor Cyan
$AssetCopied = 0
$AssetUnchanged = 0
$AssetRemoved = 0

if (Sync-AssetFileIfChanged -Src $IndexSrc -Dst $IndexAsset) {
    $AssetCopied++
} else {
    $AssetUnchanged++
}

if (Test-Path -LiteralPath $UiSrc) {
    if (-not (Test-Path -LiteralPath $UiAsset)) {
        New-Item -ItemType Directory -Force -Path $UiAsset | Out-Null
    }
    $UiSrcRoot = [System.IO.Path]::GetFullPath($UiSrc).TrimEnd('\', '/') + '\'
    $UiDstRoot = [System.IO.Path]::GetFullPath($UiAsset).TrimEnd('\', '/') + '\'
    $ExpectedRel = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    $UiSrcFiles = Get-ChildItem -LiteralPath $UiSrc -Recurse -File -Force
    foreach ($sf in $UiSrcFiles) {
        $rel = $sf.FullName.Substring($UiSrcRoot.Length)
        [void]$ExpectedRel.Add($rel)
        $dstPath = Join-Path $UiAsset $rel
        if (Sync-AssetFileIfChanged -Src $sf.FullName -Dst $dstPath) {
            $AssetCopied++
        } else {
            $AssetUnchanged++
        }
    }

    $UiDstFiles = Get-ChildItem -LiteralPath $UiAsset -Recurse -File -Force
    foreach ($df in $UiDstFiles) {
        $rel = $df.FullName.Substring($UiDstRoot.Length)
        if (-not $ExpectedRel.Contains($rel)) {
            Remove-Item -Force -LiteralPath $df.FullName
            $AssetRemoved++
        }
    }

    $UiDstDirs = Get-ChildItem -LiteralPath $UiAsset -Recurse -Directory -Force |
        Sort-Object { $_.FullName.Length } -Descending
    foreach ($dd in $UiDstDirs) {
        if (-not (Get-ChildItem -LiteralPath $dd.FullName -Force)) {
            Remove-Item -Force -LiteralPath $dd.FullName
        }
    }
}
Write-Host ("  Assets -> copiados: {0}, sin cambios: {1}, eliminados: {2}" -f $AssetCopied, $AssetUnchanged, $AssetRemoved) -ForegroundColor DarkGray

Write-Host '[3/4] Compilando Mando.exe desde src\*.cs...' -ForegroundColor Cyan
$RunningProcs = Get-Process Mando -ErrorAction SilentlyContinue
if ($RunningProcs) {
    $RunningProcs | Stop-Process -Force
    $RunningProcs | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400
}

$NvOrphans = Get-CimInstance Win32_Process -Filter "Name = 'nvidia-smi.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*--query-gpu*' }
if ($NvOrphans) {
    foreach ($p in $NvOrphans) {
        Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue
    }
    Start-Sleep -Milliseconds 300
}

$CsFiles = Get-ChildItem -Path $SrcDir -Filter '*.cs' -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName }
if (-not $CsFiles -or $CsFiles.Count -eq 0) { throw "No se encontraron archivos .cs en $SrcDir" }

$CscIconArgs = @()
if (Test-Path -LiteralPath $IconPath) { $CscIconArgs += "/win32icon:$IconPath" }

& $Csc /nologo /target:winexe /optimize+ "/out:$ExeOut" @CscIconArgs `
    /r:System.dll `
    /r:System.Core.dll `
    /r:System.Drawing.dll `
    /r:System.Management.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Runtime.dll `
    '/r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll' `
    '/r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.InteropServices.WindowsRuntime.dll' `
    '/r:C:\Windows\System32\WinMetadata\Windows.Media.winmd' `
    '/r:C:\Windows\System32\WinMetadata\Windows.Foundation.winmd' `
    '/r:C:\Windows\System32\WinMetadata\Windows.Storage.winmd' `
    '/r:C:\Windows\System32\WinMetadata\Windows.Devices.winmd' `
    $CsFiles
if ($LASTEXITCODE -ne 0) { throw "Error compilando Mando.exe (exit $LASTEXITCODE)" }
Write-Host "OK -> $ExeOut" -ForegroundColor Green

if ($Apk -or $Install) {
    Write-Host '[4/4] Compilando APK Android Mando Hub...' -ForegroundColor Cyan
    if ([string]::IsNullOrEmpty($env:JAVA_HOME) -or -not (Test-Path $env:JAVA_HOME)) {
        $env:JAVA_HOME = 'C:\Android\jdk17'
    }
    if ([string]::IsNullOrEmpty($env:ANDROID_HOME) -or -not (Test-Path $env:ANDROID_HOME)) {
        $env:ANDROID_HOME = 'C:\Android\Sdk'
    }
    Push-Location (Join-Path $Root 'android')
    try {
        $GradleBat = 'C:\Android\gradle\bin\gradle.bat'
        if (-not (Test-Path $GradleBat)) {
            $GradleCmd = Get-Command gradle -ErrorAction SilentlyContinue
            if ($GradleCmd) { $GradleBat = $GradleCmd.Source }
            else { throw 'No se encontro Gradle (ni C:\Android\gradle\bin\gradle.bat ni gradle en PATH)' }
        }
        & $GradleBat assembleDebug --no-daemon
        if ($LASTEXITCODE -ne 0) { throw "Error compilando APK (exit $LASTEXITCODE)" }
    }
    finally { Pop-Location }

    if ($Install) {
        $AdbCmd = Get-Command adb -ErrorAction SilentlyContinue
        $Adb = if ($AdbCmd) { $AdbCmd.Source } else { Join-Path $env:ANDROID_HOME 'platform-tools\adb.exe' }
        if (-not (Test-Path $Adb)) { $Adb = 'C:\Android\Sdk\platform-tools\adb.exe' }
        $ApkPath = Join-Path $Root 'android\app\build\outputs\apk\debug\app-debug.apk'
        $AdbArgs = @()
        if ($Device) { $AdbArgs += '-s', $Device }
        & $Adb @AdbArgs install -r $ApkPath
        if ($LASTEXITCODE -ne 0) { throw 'Error instalando APK via ADB' }
        try { & $Adb @AdbArgs shell appops set com.guillebrito.mando.hub WRITE_SETTINGS allow 2>$null } catch { }
        try { & $Adb @AdbArgs shell appops set com.guillebrito.mando.hub SCHEDULE_EXACT_ALARM allow 2>$null } catch { }
        try { & $Adb @AdbArgs shell pm grant com.guillebrito.mando.hub android.permission.RECORD_AUDIO 2>$null } catch { }
        & $Adb @AdbArgs shell am force-stop com.guillebrito.mando.hub
        & $Adb @AdbArgs shell am start -n com.guillebrito.mando.hub/.MainActivity
        Write-Host 'OK -> APK Mando Hub instalado y abierto' -ForegroundColor Green
    }
}

if ($RemoteApk -or $InstallRemote) {
    Write-Host '[Remote] Compilando APK Android Mando Remote...' -ForegroundColor Cyan
    if ([string]::IsNullOrEmpty($env:JAVA_HOME) -or -not (Test-Path $env:JAVA_HOME)) {
        $env:JAVA_HOME = 'C:\Android\jdk17'
    }
    if ([string]::IsNullOrEmpty($env:ANDROID_HOME) -or -not (Test-Path $env:ANDROID_HOME)) {
        $env:ANDROID_HOME = 'C:\Android\Sdk'
    }
    Push-Location (Join-Path $Root 'android-remote')
    try {
        $GradleBat = 'C:\Android\gradle\bin\gradle.bat'
        if (-not (Test-Path $GradleBat)) {
            $GradleCmd = Get-Command gradle -ErrorAction SilentlyContinue
            if ($GradleCmd) { $GradleBat = $GradleCmd.Source }
            else { throw 'No se encontro Gradle (ni C:\Android\gradle\bin\gradle.bat ni gradle en PATH)' }
        }
        & $GradleBat assembleDebug --no-daemon
        if ($LASTEXITCODE -ne 0) { throw "Error compilando APK Remote (exit $LASTEXITCODE)" }
    }
    finally { Pop-Location }
    $RemoteApkPath = Join-Path $Root 'android-remote\app\build\outputs\apk\debug\app-debug.apk'
    Write-Host "OK -> $RemoteApkPath" -ForegroundColor Green

    if ($InstallRemote) {
        $AdbCmd = Get-Command adb -ErrorAction SilentlyContinue
        $Adb = if ($AdbCmd) { $AdbCmd.Source } else { Join-Path $env:ANDROID_HOME 'platform-tools\adb.exe' }
        if (-not (Test-Path $Adb)) { $Adb = 'C:\Android\Sdk\platform-tools\adb.exe' }
        $RemoteAdbArgs = @()
        if ($RemoteDevice) { $RemoteAdbArgs += '-s', $RemoteDevice }
        & $Adb @RemoteAdbArgs install -r $RemoteApkPath
        if ($LASTEXITCODE -ne 0) { throw 'Error instalando APK Remote via ADB' }
        & $Adb @RemoteAdbArgs shell am force-stop com.guillebrito.mando.remote
        & $Adb @RemoteAdbArgs shell am start -n com.guillebrito.mando.remote/.MainActivity
        Write-Host 'OK -> APK Mando Remote instalado y abierto' -ForegroundColor Green
    }
}

if ($Run) {
    Write-Host 'Iniciando Mando.exe en segundo plano...' -ForegroundColor Cyan
    Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = '"' + $ExeOut + '"'; CurrentDirectory = $Root } | Out-Null
    Start-Sleep -Seconds 1
    Write-Host 'OK -> Mando.exe ejecutándose' -ForegroundColor Green
}

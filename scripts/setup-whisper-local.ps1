$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Root)) { $Root = 'e:\Mando' }

$WhisperDir = Join-Path $Root 'voice-local\whisper'
if (-not (Test-Path -LiteralPath $WhisperDir)) {
    New-Item -ItemType Directory -Force -Path $WhisperDir | Out-Null
}

$CliPath = Join-Path $WhisperDir 'whisper-cli.exe'
$ModelPath = Join-Path $WhisperDir 'ggml-small-q5_1.bin'
$FallbackZipUrl = 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip'
$ModelUrl = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin'

# 1. Descargar e instalar binarios whisper.cpp x64
$HasCli = Test-Path -LiteralPath $CliPath -PathType Leaf
$HasDlls = (Get-ChildItem -LiteralPath $WhisperDir -Filter '*.dll' -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0

if (-not ($HasCli -and $HasDlls)) {
    $ZipUrl = $FallbackZipUrl
    Write-Host '[1/3] Consultando ultima release de ggml-org/whisper.cpp...' -ForegroundColor Cyan
    try {
        $Headers = @{ 'User-Agent' = 'Mando-Setup' }
        $Release = Invoke-RestMethod -Uri 'https://api.github.com/repos/ggml-org/whisper.cpp/releases/latest' -Headers $Headers -TimeoutSec 20
        if ($Release -and $Release.assets) {
            $Asset = $Release.assets | Where-Object { $_.name -eq 'whisper-bin-x64.zip' } | Select-Object -First 1
            if ($Asset -and $Asset.browser_download_url) {
                $ZipUrl = $Asset.browser_download_url
                Write-Host ("  Encontrada release {0}: {1}" -f $Release.tag_name, $ZipUrl) -ForegroundColor DarkGray
            }
        }
    }
    catch {
        Write-Host ("  No se pudo consultar API de GitHub ({0}); usando URL fallback." -f $_.Exception.Message) -ForegroundColor Yellow
    }

    $TmpZip = Join-Path ([System.IO.Path]::GetTempPath()) ("whisper-bin-x64-{0}.zip" -f ([Guid]::NewGuid().ToString('N')))
    $TmpExtract = Join-Path ([System.IO.Path]::GetTempPath()) ("whisper-extract-{0}" -f ([Guid]::NewGuid().ToString('N')))
    try {
        Write-Host ("  Descargando {0}..." -f $ZipUrl) -ForegroundColor Cyan
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $ZipUrl -OutFile $TmpZip -UseBasicParsing -TimeoutSec 180
        $ProgressPreference = 'Continue'

        Write-Host '  Extrayendo whisper-cli.exe y *.dll...' -ForegroundColor Cyan
        Expand-Archive -LiteralPath $TmpZip -DestinationPath $TmpExtract -Force

        $BinFiles = Get-ChildItem -LiteralPath $TmpExtract -Recurse -File | Where-Object {
            $_.Name -ieq 'whisper-cli.exe' -or $_.Extension -ieq '.dll'
        }
        if (-not $BinFiles -or $BinFiles.Count -eq 0) {
            throw 'El archivo descargado no contiene whisper-cli.exe ni DLLs.'
        }

        foreach ($f in $BinFiles) {
            $dst = Join-Path $WhisperDir $f.Name
            Copy-Item -LiteralPath $f.FullName -Destination $dst -Force
        }
        Write-Host ("  OK -> {0} archivos copiados a {1}" -f $BinFiles.Count, $WhisperDir) -ForegroundColor Green
    }
    finally {
        if (Test-Path -LiteralPath $TmpZip) { Remove-Item -LiteralPath $TmpZip -Force -ErrorAction SilentlyContinue }
        if (Test-Path -LiteralPath $TmpExtract) { Remove-Item -LiteralPath $TmpExtract -Recurse -Force -ErrorAction SilentlyContinue }
    }
}
else {
    Write-Host '[1/3] Binarios whisper-cli.exe y DLLs ya presentes, omitiendo descarga.' -ForegroundColor DarkGray
}

# 2. Descargar modelo ggml-small-q5_1.bin (~190 MB)
$MinModelBytes = 104857600
if ((Test-Path -LiteralPath $ModelPath -PathType Leaf) -and ((Get-Item -LiteralPath $ModelPath).Length -gt $MinModelBytes)) {
    $SizeMb = [Math]::Round((Get-Item -LiteralPath $ModelPath).Length / 1MB, 1)
    Write-Host ("[2/3] Modelo ggml-small-q5_1.bin ya presente ({0} MB), omitiendo descarga." -f $SizeMb) -ForegroundColor DarkGray
}
else {
    Write-Host '[2/3] Descargando modelo ggml-small-q5_1.bin (~181 MB)...' -ForegroundColor Cyan
    $TmpModel = $ModelPath + '.part'
    try {
        if (Test-Path -LiteralPath $TmpModel) { Remove-Item -LiteralPath $TmpModel -Force -ErrorAction SilentlyContinue }
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $ModelUrl -OutFile $TmpModel -UseBasicParsing -TimeoutSec 600
        $ProgressPreference = 'Continue'
        $Len = (Get-Item -LiteralPath $TmpModel).Length
        if ($Len -le $MinModelBytes) {
            throw ("Descarga incompleta del modelo ({0} bytes)." -f $Len)
        }
        Move-Item -LiteralPath $TmpModel -Destination $ModelPath -Force
        $SizeMb = [Math]::Round($Len / 1MB, 1)
        Write-Host ("  OK -> {0} ({1} MB)" -f $ModelPath, $SizeMb) -ForegroundColor Green
    }
    finally {
        if (Test-Path -LiteralPath $TmpModel) { Remove-Item -LiteralPath $TmpModel -Force -ErrorAction SilentlyContinue }
    }
}

# 3. Verificar ejecucion de whisper-cli.exe
Write-Host '[3/3] Verificando whisper-cli.exe --help...' -ForegroundColor Cyan
if (-not (Test-Path -LiteralPath $CliPath -PathType Leaf)) {
    throw "No se encontro $CliPath"
}
$PrevEap = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $HelpOutput = & $CliPath --help 2>&1
    $ExitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = $PrevEap
}
if ($ExitCode -ne 0) {
    throw ("whisper-cli.exe --help fallo con exit code {0}: {1}" -f $ExitCode, ($HelpOutput -join "`n"))
}
Write-Host 'OK -> whisper.cpp local listo y verificado.' -ForegroundColor Green

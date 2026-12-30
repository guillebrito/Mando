param(
    [string]$TargetDir = "",
    [switch]$Local,
    [switch]$Cuda,
    [switch]$CpuOnly,
    [string]$Model = "",
    [switch]$SetEnv
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

if ($Cuda -and $CpuOnly) {
    throw 'No se pueden usar -Cuda y -CpuOnly al mismo tiempo.'
}

$Root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($Root)) { $Root = 'e:\Mando' }

# Resolver directorio destino
if ([string]::IsNullOrWhiteSpace($TargetDir)) {
    if ((-not $Local) -and (Test-Path -LiteralPath 'E:\')) {
        $TargetDir = 'E:\AI\whisper'
    }
    else {
        $TargetDir = Join-Path $Root 'voice-local\whisper'
    }
}
$TargetDir = [System.IO.Path]::GetFullPath($TargetDir).TrimEnd('\')

if (-not (Test-Path -LiteralPath $TargetDir)) {
    New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null
}

function Test-NvidiaGpu {
    $nvidiaSmi = Get-Command 'nvidia-smi' -ErrorAction SilentlyContinue
    if (-not $nvidiaSmi) {
        return $false
    }
    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $out = & $nvidiaSmi.Source --query-gpu=name --format=csv,noheader 2>&1
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevEap
    }
    return ($code -eq 0 -and -not [string]::IsNullOrWhiteSpace(($out -join '')))
}

function Invoke-FileDownload {
    param(
        [Parameter(Mandatory = $true)][string]$Url,
        [Parameter(Mandatory = $true)][string]$OutFile,
        [int]$TimeoutSec = 900
    )

    $curlCmd = Get-Command 'curl.exe' -ErrorAction SilentlyContinue
    if ($curlCmd) {
        Write-Host ("  Usando curl.exe -> {0}" -f $Url) -ForegroundColor DarkGray
        $prevEap = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            & $curlCmd.Source -L --fail --retry 3 --retry-delay 2 -sS --max-time $TimeoutSec -o $OutFile $Url
            $curlCode = $LASTEXITCODE
        }
        finally {
            $ErrorActionPreference = $prevEap
        }
        if ($curlCode -eq 0 -and (Test-Path -LiteralPath $OutFile -PathType Leaf) -and ((Get-Item -LiteralPath $OutFile).Length -gt 0)) {
            return
        }
        Write-Host ("  curl.exe fallo (exit {0}); probando fallback con Invoke-WebRequest..." -f $curlCode) -ForegroundColor Yellow
        if (Test-Path -LiteralPath $OutFile) {
            Remove-Item -LiteralPath $OutFile -Force -ErrorAction SilentlyContinue
        }
    }

    Write-Host ("  Usando Invoke-WebRequest -> {0}" -f $Url) -ForegroundColor DarkGray
    $prevProg = $ProgressPreference
    try {
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $Url -OutFile $OutFile -UseBasicParsing -TimeoutSec $TimeoutSec
    }
    finally {
        $ProgressPreference = $prevProg
    }
}

# Resolver backend CUDA vs CPU
if ($Cuda) {
    $UseCuda = $true
}
elseif ($CpuOnly) {
    $UseCuda = $false
}
else {
    $UseCuda = Test-NvidiaGpu
}

# Resolver modelo
if ([string]::IsNullOrWhiteSpace($Model)) {
    $Model = if ($UseCuda) { 'large-v3-turbo-q5_0' } else { 'small-q5_1' }
}

$ModelKey = $Model.Trim().ToLowerInvariant()
switch ($ModelKey) {
    'large-v3-turbo-q5_0' {
        $ModelFile = 'ggml-large-v3-turbo-q5_0.bin'
        $MinModelBytes = 419430400 # 400 MB
        $ApproxSizeLabel = '~547 MB'
    }
    'small-q5_1' {
        $ModelFile = 'ggml-small-q5_1.bin'
        $MinModelBytes = 104857600 # 100 MB
        $ApproxSizeLabel = '~181 MB'
    }
    default {
        throw ("Modelo no soportado: '{0}'. Opciones validas: large-v3-turbo-q5_0, small-q5_1" -f $Model)
    }
}

$ModeLabel = if ($UseCuda) { 'CUDA 12.4.0' } else { 'CPU' }
Write-Host ("Destino: {0} | Modo: {1} | Modelo: {2}" -f $TargetDir, $ModeLabel, $ModelKey) -ForegroundColor Cyan

$CliPath = Join-Path $TargetDir 'whisper-cli.exe'
$ServerPath = Join-Path $TargetDir 'whisper-server.exe'
$CudaDllPath = Join-Path $TargetDir 'ggml-cuda.dll'
$ModelPath = Join-Path $TargetDir $ModelFile

$AssetName = if ($UseCuda) { 'whisper-bin-win-cuda-12.4.0-x64.zip' } else { 'whisper-bin-x64.zip' }
$FallbackTag = 'b5907'
$FallbackZipUrl = "https://github.com/ggml-org/whisper.cpp/releases/download/$FallbackTag/$AssetName"
$ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/$ModelFile"

# 1. Descargar e instalar binarios whisper.cpp x64
$HasCli = Test-Path -LiteralPath $CliPath -PathType Leaf
$HasServer = Test-Path -LiteralPath $ServerPath -PathType Leaf
$HasDlls = (Get-ChildItem -LiteralPath $TargetDir -Filter '*.dll' -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0
$HasCudaDll = (-not $UseCuda) -or (Test-Path -LiteralPath $CudaDllPath -PathType Leaf)

if (-not ($HasCli -and $HasServer -and $HasDlls -and $HasCudaDll)) {
    $ZipUrl = $FallbackZipUrl
    Write-Host ("[1/3] Consultando releases de ggml-org/whisper.cpp para {0}..." -f $AssetName) -ForegroundColor Cyan
    try {
        $Headers = @{ 'User-Agent' = 'Mando-Setup' }
        $Releases = Invoke-RestMethod -Uri 'https://api.github.com/repos/ggml-org/whisper.cpp/releases?per_page=10' -Headers $Headers -TimeoutSec 20
        $Found = $false
        foreach ($Rel in $Releases) {
            if ($Rel -and $Rel.assets) {
                $Asset = $Rel.assets | Where-Object { $_.name -eq $AssetName } | Select-Object -First 1
                if ($Asset -and $Asset.browser_download_url) {
                    $ZipUrl = $Asset.browser_download_url
                    Write-Host ("  Encontrada release {0}: {1}" -f $Rel.tag_name, $ZipUrl) -ForegroundColor DarkGray
                    $Found = $true
                    break
                }
            }
        }
        if (-not $Found) {
            Write-Host ("  Asset no encontrado en las ultimas releases; usando fallback {0}." -f $FallbackTag) -ForegroundColor Yellow
        }
    }
    catch {
        Write-Host ("  No se pudo consultar API de GitHub ({0}); usando URL fallback {1}." -f $_.Exception.Message, $FallbackTag) -ForegroundColor Yellow
    }

    $TmpZip = Join-Path ([System.IO.Path]::GetTempPath()) ("whisper-bin-{0}.zip" -f ([Guid]::NewGuid().ToString('N')))
    $TmpExtract = Join-Path ([System.IO.Path]::GetTempPath()) ("whisper-extract-{0}" -f ([Guid]::NewGuid().ToString('N')))
    try {
        Write-Host ("  Descargando {0}..." -f $AssetName) -ForegroundColor Cyan
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        Invoke-FileDownload -Url $ZipUrl -OutFile $TmpZip -TimeoutSec 900
        $sw.Stop()
        $ZipMb = [Math]::Round((Get-Item -LiteralPath $TmpZip).Length / 1MB, 1)
        Write-Host ("  Descarga completada ({0} MB en {1}s)." -f $ZipMb, [Math]::Round($sw.Elapsed.TotalSeconds, 1)) -ForegroundColor DarkGray

        Write-Host '  Extrayendo whisper-cli.exe, whisper-server.exe y *.dll...' -ForegroundColor Cyan
        New-Item -ItemType Directory -Force -Path $TmpExtract | Out-Null
        try {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            [System.IO.Compression.ZipFile]::ExtractToDirectory($TmpZip, $TmpExtract)
        }
        catch {
            Write-Host ("  ZipFile fallo ({0}); usando Expand-Archive..." -f $_.Exception.Message) -ForegroundColor Yellow
            Expand-Archive -LiteralPath $TmpZip -DestinationPath $TmpExtract -Force
        }

        $BinFiles = Get-ChildItem -LiteralPath $TmpExtract -Recurse -File | Where-Object {
            $_.Name -ieq 'whisper-cli.exe' -or $_.Name -ieq 'whisper-server.exe' -or $_.Extension -ieq '.dll'
        }
        if (-not $BinFiles -or $BinFiles.Count -eq 0) {
            throw 'El archivo descargado no contiene whisper-cli.exe, whisper-server.exe ni DLLs.'
        }

        foreach ($f in $BinFiles) {
            $dst = Join-Path $TargetDir $f.Name
            Copy-Item -LiteralPath $f.FullName -Destination $dst -Force
        }
        Write-Host ("  OK -> {0} archivos copiados a {1}" -f $BinFiles.Count, $TargetDir) -ForegroundColor Green

        if ($UseCuda -and -not (Test-Path -LiteralPath $CudaDllPath -PathType Leaf)) {
            throw ("No se encontro ggml-cuda.dll despues de extraer {0}." -f $AssetName)
        }
    }
    finally {
        if (Test-Path -LiteralPath $TmpZip) { Remove-Item -LiteralPath $TmpZip -Force -ErrorAction SilentlyContinue }
        if (Test-Path -LiteralPath $TmpExtract) { Remove-Item -LiteralPath $TmpExtract -Recurse -Force -ErrorAction SilentlyContinue }
    }
}
else {
    Write-Host ("[1/3] Binarios whisper-cli.exe, whisper-server.exe y DLLs ({0}) ya presentes, omitiendo descarga." -f $ModeLabel) -ForegroundColor DarkGray
}

# 2. Descargar modelo
if ((Test-Path -LiteralPath $ModelPath -PathType Leaf) -and ((Get-Item -LiteralPath $ModelPath).Length -gt $MinModelBytes)) {
    $SizeMb = [Math]::Round((Get-Item -LiteralPath $ModelPath).Length / 1MB, 1)
    Write-Host ("[2/3] Modelo {0} ya presente ({1} MB), omitiendo descarga." -f $ModelFile, $SizeMb) -ForegroundColor DarkGray
}
else {
    Write-Host ("[2/3] Descargando modelo {0} ({1})..." -f $ModelFile, $ApproxSizeLabel) -ForegroundColor Cyan
    $TmpModel = $ModelPath + '.part'
    try {
        if (Test-Path -LiteralPath $TmpModel) { Remove-Item -LiteralPath $TmpModel -Force -ErrorAction SilentlyContinue }
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        Invoke-FileDownload -Url $ModelUrl -OutFile $TmpModel -TimeoutSec 900
        $sw.Stop()
        $Len = (Get-Item -LiteralPath $TmpModel).Length
        if ($Len -le $MinModelBytes) {
            throw ("Descarga incompleta del modelo ({0} bytes)." -f $Len)
        }
        Move-Item -LiteralPath $TmpModel -Destination $ModelPath -Force
        $SizeMb = [Math]::Round($Len / 1MB, 1)
        Write-Host ("  OK -> {0} ({1} MB en {2}s)" -f $ModelPath, $SizeMb, [Math]::Round($sw.Elapsed.TotalSeconds, 1)) -ForegroundColor Green
    }
    finally {
        if (Test-Path -LiteralPath $TmpModel) { Remove-Item -LiteralPath $TmpModel -Force -ErrorAction SilentlyContinue }
    }
}

# 3. Verificar ejecucion de whisper-cli.exe y whisper-server.exe
Write-Host '[3/3] Verificando whisper-cli.exe --help y whisper-server.exe --help...' -ForegroundColor Cyan
if (-not (Test-Path -LiteralPath $CliPath -PathType Leaf)) {
    throw "No se encontro $CliPath"
}
if (-not (Test-Path -LiteralPath $ServerPath -PathType Leaf)) {
    throw "No se encontro $ServerPath"
}
$PrevEap = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $HelpOutput = & $CliPath --help 2>&1
    $ExitCode = $LASTEXITCODE
    $ServerHelpOutput = & $ServerPath --help 2>&1
    $ServerExitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = $PrevEap
}
if ($ExitCode -ne 0) {
    throw ("whisper-cli.exe --help fallo con exit code {0}: {1}" -f $ExitCode, ($HelpOutput -join "`n"))
}
if ($ServerExitCode -ne 0) {
    throw ("whisper-server.exe --help fallo con exit code {0}: {1}" -f $ServerExitCode, ($ServerHelpOutput -join "`n"))
}

$ServerHelpText = ($ServerHelpOutput | ForEach-Object { $_.ToString() }) -join "`n"
$CudaLines = $ServerHelpText -split "`n" | Where-Object { $_ -match 'cuda|CUDA|ggml-cuda' }
if ($UseCuda) {
    if ($CudaLines) {
        Write-Host ("  CUDA detectado en salida de whisper-server: {0}" -f ($CudaLines -join ' | ').Trim()) -ForegroundColor DarkGray
    }
    else {
        Write-Host '  Aviso: whisper-server.exe --help salio 0 pero no menciono CUDA explicitamente.' -ForegroundColor Yellow
    }
}

Write-Host ("OK -> whisper.cpp ({0}) listo y verificado en {1}." -f $ModeLabel, $TargetDir) -ForegroundColor Green

# 4. Variable de entorno opcional
if ($SetEnv) {
    [Environment]::SetEnvironmentVariable('MANDO_WHISPER_DIR', $TargetDir, 'User')
    Write-Host ("OK -> Variable de entorno de usuario MANDO_WHISPER_DIR = {0}" -f $TargetDir) -ForegroundColor Green
}

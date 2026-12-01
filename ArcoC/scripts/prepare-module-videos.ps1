<#
.SYNOPSIS
  Genera las versiones web de los videos master de un módulo del curso.

.DESCRIPTION
  Toma los masters del módulo, "M0<N>_V<k>_<Tema>.mp4" (o con el nombre anterior,
  "M0<N>_V<k>_Master_<Tema>.mp4"), y escribe en client/public/videos/modulo<N>/ los
  archivos "M0<N>_V<k>_<Tema>.mp4" listos para web:
    - H.264 (High, yuv420p) con CRF limitado por -MaxRate (~4 Mbps por defecto)
    - AAC-LC estéreo 160 kbps
    - faststart: el índice (moov) va al inicio, así la reproducción arranca sin
      tener que descargar el final del archivo.
  Si -SourceDir tiene una subcarpeta por módulo (M01, M02…), los masters se buscan
  en la del módulo; si no, en -SourceDir. Debe haber un solo master por video.
  Los masters nunca se modifican. Los archivos ya generados se omiten si son más
  nuevos que su master (usa -Force para regenerarlos).

  Al final imprime lo que hay que registrar en la malla:
    - el videoSrc de cada video para client/src/lib/courseConfig.js ('/videos/modulo<N>/<archivo>.mp4');
    - las duraciones para VIDEO_DURATION_SECONDS de server/config/curriculum.js (en
      producción definen el tiempo mínimo de visualización).

.EXAMPLE
  .\scripts\prepare-module-videos.ps1 -Module 2 -SourceDir "C:\Oscar\Src_arcoenc\Video\Master"
  Con los masters en C:\Oscar\Src_arcoenc\Video\Master\M02\ (subcarpeta del módulo).
#>
param(
    [Parameter(Mandatory = $true)][ValidateRange(1, 9)][int]$Module,
    [Parameter(Mandatory = $true)][string]$SourceDir,
    [string]$OutputDir,
    [ValidateRange(16, 30)][int]$Crf = 21,
    [string]$MaxRate = '4M',
    [string]$Preset = 'slow',
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

function Find-FFmpeg {
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    # La sesión actual puede no tener el PATH actualizado tras "winget install".
    $dirs = @()
    $dirs += [Environment]::GetEnvironmentVariable('Path', 'User') -split ';'
    $dirs += [Environment]::GetEnvironmentVariable('Path', 'Machine') -split ';'
    foreach ($dir in $dirs) {
        if ([string]::IsNullOrWhiteSpace($dir)) { continue }
        $candidate = Join-Path $dir 'ffmpeg.exe'
        if (Test-Path $candidate) { return $candidate }
    }
    throw 'No se encontró ffmpeg. Instálalo con: winget install Gyan.FFmpeg'
}

# Número del video (k) en "M0<N>_V<k>_...".
function Get-VideoNumber([System.IO.FileInfo]$Master) {
    return [int]([regex]::Match($Master.Name, '_V(\d+)_').Groups[1].Value)
}

# Nombre de la versión web: sin "_Master_" y con la extensión en minúsculas (la URL la usa tal cual).
function Get-WebVideoName([System.IO.FileInfo]$Master) {
    return ($Master.BaseName -replace '_Master_', '_') + '.mp4'
}

if (-not (Test-Path $SourceDir -PathType Container)) { throw "No existe la carpeta de masters: $SourceDir" }
$moduleDir = Join-Path $SourceDir ('M{0:D2}' -f $Module)
if (Test-Path $moduleDir -PathType Container) { $SourceDir = $moduleDir }
if (-not $OutputDir) {
    $OutputDir = Join-Path $PSScriptRoot ("..\client\public\videos\modulo{0}" -f $Module)
}
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)

$ffmpeg = Find-FFmpeg
$namePattern = '^M{0:D2}_V\d+_.+\.mp4$' -f $Module
$masters = @(Get-ChildItem -Path $SourceDir -File |
    Where-Object { $_.Name -match $namePattern -and $_.Name -notmatch '\.partial\.mp4$' } |
    Sort-Object Name)
if ($masters.Count -eq 0) {
    throw ("No hay masters del módulo {0} (M{0:D2}_V<k>_<Tema>.mp4) en {1}" -f $Module, $SourceDir)
}
$repeated = @($masters | Group-Object { Get-VideoNumber $_ } | Where-Object { $_.Count -gt 1 })
if ($repeated.Count -gt 0) {
    $names = ($repeated | ForEach-Object { $_.Group | ForEach-Object { $_.Name } }) -join ', '
    throw "Hay más de un master para el mismo video ($names) en $SourceDir. Deja uno por video."
}
Write-Host "Masters del módulo $Module en: $SourceDir"
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$bufSize = if ($MaxRate -match '^(\d+)M$') { '{0}M' -f ([int]$Matches[1] * 2) } else { $MaxRate }

foreach ($master in $masters) {
    $outName = Get-WebVideoName $master
    $outPath = Join-Path $OutputDir $outName
    $tmpPath = "$outPath.partial.mp4"

    if (-not $Force -and (Test-Path $outPath) -and ((Get-Item $outPath).LastWriteTime -gt $master.LastWriteTime)) {
        Write-Host "= $outName ya está actualizado (usa -Force para regenerarlo)"
        continue
    }

    Write-Host "> $($master.Name) -> $outName"
    $ffArgs = @(
        '-hide_banner', '-nostats', '-loglevel', 'error', '-y',
        '-i', $master.FullName,
        '-map', '0:v:0', '-map', '0:a:0?',
        '-c:v', 'libx264', '-preset', $Preset, '-crf', $Crf,
        '-maxrate', $MaxRate, '-bufsize', $bufSize,
        '-profile:v', 'high', '-pix_fmt', 'yuv420p',
        '-c:a', 'aac', '-b:a', '160k', '-ac', '2',
        '-movflags', '+faststart',
        $tmpPath
    )
    $started = Get-Date
    # PowerShell 5.1 convierte cualquier línea de stderr de un ejecutable nativo en un
    # error; con 'Stop' abortaría el script aunque ffmpeg termine bien. Se decide por
    # el código de salida.
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $ffmpeg @ffArgs 2>&1 | ForEach-Object { Write-Host "  ffmpeg: $_" }
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousPreference
    }
    if ($exitCode -ne 0) {
        if (Test-Path $tmpPath) { Remove-Item $tmpPath -Force }
        throw "ffmpeg falló con $($master.Name) (código $exitCode)"
    }
    Move-Item -Force $tmpPath $outPath
    $mb = (Get-Item $outPath).Length / 1MB
    $minutes = ((Get-Date) - $started).TotalMinutes
    Write-Host ("  listo en {0:N1} min: {1:N1} MB (master: {2:N1} MB)" -f $minutes, $mb, ($master.Length / 1MB))
}

Write-Host "Videos del módulo $Module en: $OutputDir"

# Lo que hay que registrar en la malla: videoSrc (courseConfig.js) y duración (curriculum.js)
$ffprobe = Join-Path (Split-Path $ffmpeg -Parent) 'ffprobe.exe'
$sources = @()
$durations = @()
foreach ($master in $masters) {
    $outName = Get-WebVideoName $master
    $outPath = Join-Path $OutputDir $outName
    if (-not (Test-Path $outPath)) { continue }
    $step = 'm{0}_v{1}' -f $Module, (Get-VideoNumber $master)
    $sources += "  ${step}: videoSrc: '/videos/modulo$Module/$outName'"
    if (Test-Path $ffprobe) {
        $previousPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $seconds = & $ffprobe -v error -show_entries format=duration -of csv=p=0 $outPath 2>$null
        $ErrorActionPreference = $previousPreference
        $durations += "${step}: $([math]::Floor([double]$seconds))"
    }
}
Write-Host "videoSrc para client/src/lib/courseConfig.js:"
$sources | ForEach-Object { Write-Host $_ }
if ($durations.Count -gt 0) {
    Write-Host "Duraciones para VIDEO_DURATION_SECONDS en server/config/curriculum.js:"
    Write-Host ("  " + ($durations -join ', ') + ',')
}

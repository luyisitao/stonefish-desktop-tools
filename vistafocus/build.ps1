param(
    [string]$Python = "python",
    [string]$BuildRoot = (Join-Path $PSScriptRoot "build")
)

$ErrorActionPreference = "Stop"
$buildDirectory = [System.IO.Path]::GetFullPath($BuildRoot)
$modelDirectory = Join-Path $PSScriptRoot "models"
$assets = @{
    "face_landmarker.task" = "64184E229B263107BC2B804C6625DB1341FF2BB731874B0BCC2FE6544E0BC9FF"
    "pose_landmarker_lite.task" = "59929E1D1EE95287735DDD833B19CF4AC46D29BC7AFDDBBF6753C459690D574A"
}
foreach ($name in $assets.Keys) {
    $asset = Join-Path $modelDirectory $name
    if ((Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash -ne $assets[$name]) {
        throw "Unexpected SHA-256 for $name"
    }
}

New-Item -ItemType Directory -Force -Path $buildDirectory | Out-Null
$distDirectory = Join-Path $buildDirectory "dist"
Push-Location -LiteralPath $PSScriptRoot
try {
    & $Python -m PyInstaller --noconfirm --onedir --windowed --name VistaFocus `
        --specpath $buildDirectory --workpath (Join-Path $buildDirectory "temp") `
        --distpath $distDirectory --add-data "$modelDirectory;models" `
        --collect-binaries mediapipe --hidden-import mediapipe.tasks.c app.py
    if ($LASTEXITCODE -ne 0) {
        throw "PyInstaller build failed with exit code $LASTEXITCODE"
    }
} finally {
    Pop-Location
}

$appDirectory = Join-Path $distDirectory "VistaFocus"
$audioBinaries = Join-Path $appDirectory "_internal\_sounddevice_data\portaudio-binaries"
if (Test-Path -LiteralPath $audioBinaries) {
    Get-ChildItem -LiteralPath $audioBinaries -File |
        Where-Object { $_.Name -like "libportaudio*" -and $_.Name -ne "libportaudio64bit.dll" } |
        ForEach-Object { Remove-Item -LiteralPath $_.FullName }
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "README.md") -Destination $appDirectory
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "THIRD-PARTY.md") -Destination $appDirectory
$licenseDirectory = Join-Path $PSScriptRoot "licenses"
if (Test-Path -LiteralPath $licenseDirectory) {
    Copy-Item -LiteralPath $licenseDirectory -Destination $appDirectory -Recurse -Force
}
Write-Output (Join-Path $appDirectory "VistaFocus.exe")

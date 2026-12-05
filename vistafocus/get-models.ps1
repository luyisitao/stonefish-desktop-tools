$ErrorActionPreference = 'Stop'
$modelDir = Join-Path $PSScriptRoot 'models'
New-Item -ItemType Directory -Path $modelDir -Force | Out-Null
$models = @(
    @{ Name = 'face_landmarker.task'; Url = 'https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task'; Sha = '64184E229B263107BC2B804C6625DB1341FF2BB731874B0BCC2FE6544E0BC9FF' }
    @{ Name = 'pose_landmarker_lite.task'; Url = 'https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/1/pose_landmarker_lite.task'; Sha = '59929E1D1EE95287735DDD833B19CF4AC46D29BC7AFDDBBF6753C459690D574A' }
)
foreach ($model in $models) {
    $path = Join-Path $modelDir $model.Name
    if (Test-Path -LiteralPath $path) {
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $model.Sha) { continue }
        throw "Unexpected checksum for existing model: $path"
    }
    $temp = "$path.download"
    Invoke-WebRequest -Uri $model.Url -OutFile $temp -UseBasicParsing
    if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $model.Sha) {
        throw "Unexpected checksum for downloaded model: $temp"
    }
    Move-Item -LiteralPath $temp -Destination $path
}

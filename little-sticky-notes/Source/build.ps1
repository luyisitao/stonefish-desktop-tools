param([string]$OutputDirectory = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) {
    $compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compilerPath)) { throw '未找到 Windows .NET Framework 编译器。' }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$applicationPath = Join-Path $OutputDirectory '小便笺.exe'
$compileArguments = @('/nologo','/langversion:5','/target:winexe','/utf8output',
    ('/out:' + $applicationPath),
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')),
    ('/win32icon:' + (Join-Path $PSScriptRoot 'app.ico')),
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll',
    '/reference:System.Core.dll','/reference:System.Web.Extensions.dll',
    (Join-Path $PSScriptRoot 'Program.cs'),(Join-Path $PSScriptRoot 'AppData.cs'),(Join-Path $PSScriptRoot 'Showcase.cs'),(Join-Path $PSScriptRoot 'RgbColorDialog.cs'),(Join-Path $PSScriptRoot 'PaletteControls.cs'))
& $compilerPath @compileArguments
if ($LASTEXITCODE -ne 0) { throw '编译失败，请查看上面的诊断信息。' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'app.config') -Destination ($applicationPath + '.config') -Force
Write-Output ('已生成：' + $applicationPath)

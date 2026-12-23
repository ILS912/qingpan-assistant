param(
    [string]$OutDir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'release')
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw '未找到 .NET Framework 4.x C# 编译器（csc.exe）。请在 Windows 10/11 上运行此脚本。'
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$outFile = Join-Path $OutDir '清盘助手.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
$icon = Join-Path $projectRoot 'assets\app.ico'
$manifest = Join-Path $projectRoot 'app.manifest'

$compilerArgs = @(
    '/nologo'
    '/preferreduilang:en-US'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/debug-'
    '/codepage:65001'
    ('/win32icon:' + $icon)
    ('/win32manifest:' + $manifest)
    ('/resource:' + $icon + ',QingPan.app.ico')
    ('/out:' + $outFile)
    '/r:System.dll'
    '/r:System.Core.dll'
    '/r:System.Drawing.dll'
    '/r:System.Windows.Forms.dll'
) + $sources

& $csc @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码：$LASTEXITCODE"
}

$file = Get-Item -LiteralPath $outFile
$hash = (Get-FileHash -LiteralPath $outFile -Algorithm SHA256).Hash
Write-Host "已生成：$($file.FullName)"
Write-Host "大小：$($file.Length) 字节"
Write-Host "SHA256：$hash"

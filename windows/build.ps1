# 编译 Windows 端为单个 exe（不依赖安装、不依赖 .NET SDK）
$ErrorActionPreference = 'Stop'

$here = $PSScriptRoot
$projectRoot = Split-Path -Parent $here
$sources = Join-Path $here 'src'
$webPage = Join-Path $here 'web\index.html'
$manifest = Join-Path $here 'src\app.manifest'
$icon = Join-Path $here 'icon.ico'
$dist = Join-Path $projectRoot 'dist'
$exe = Join-Path $dist 'LanDrop.exe'

if (-not (Test-Path $icon)) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'tools\make-icon.ps1') -OutFile $icon
    if ($LASTEXITCODE -ne 0) { throw '图标生成失败' }
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) { throw '找不到 .NET Framework 4.x 的 csc.exe' }

New-Item -ItemType Directory -Force -Path $dist | Out-Null

$files = @(
    (Join-Path $sources 'Program.cs'),
    (Join-Path $sources 'MainForm.cs'),
    (Join-Path $sources 'Http.cs'),
    (Join-Path $sources 'LanDropServer.cs'),
    (Join-Path $sources 'AssemblyInfo.cs')
)

$refs = @(
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.IO.Compression.dll',
    '/r:System.IO.Compression.FileSystem.dll'
)

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/codepage:65001',
    '/warn:4',
    ('/win32icon:' + $icon),
    ('/win32manifest:' + $manifest),
    ('/out:' + $exe),
    ('/resource:' + $webPage + ',LanDrop.index.html')
) + $refs + $files

Write-Host '编译 Windows 端 ...'
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }

$info = Get-Item $exe
Write-Host ("完成: {0}  ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB))
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'
$manifest = Join-Path $root 'app.manifest'
$icon = Join-Path $assetsDir 'app.ico'
$out = Join-Path $distDir 'LxFluentBar.exe'

New-Item -ItemType Directory -Path $distDir -Force | Out-Null
New-Item -ItemType Directory -Path $assetsDir -Force | Out-Null

if (-not (Test-Path $icon)) {
    & (Join-Path $root 'make-icon.ps1') $icon
}

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path $csc)) {
    $csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
    $fw = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319'
}
if (-not (Test-Path $csc)) { throw '未找到 .NET Framework 编译器 csc.exe' }

$sources = Get-ChildItem (Join-Path $srcDir '*.cs') | ForEach-Object { $_.FullName }
$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    "/out:$out",
    "/win32manifest:$manifest",
    "/r:$fw\System.Windows.Forms.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Web.Extensions.dll"
)
if (Test-Path $icon) { $cscArgs += "/win32icon:$icon" }
$cscArgs += $sources

$output = & $csc $cscArgs 2>&1
$output | ForEach-Object { Write-Output $_ }
if ($LASTEXITCODE -ne 0) { throw "编译失败 (exit $LASTEXITCODE)" }
Write-Output "编译成功: $out"

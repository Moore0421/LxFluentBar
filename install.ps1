$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcExe = Join-Path $root 'dist\LxFluentBar.exe'
if (-not (Test-Path $srcExe)) { throw '未找到 dist\LxFluentBar.exe，请先运行 build.ps1' }

$installDir = Join-Path $env:LOCALAPPDATA 'LxMusicFlyout'
$backupDir = Join-Path $installDir 'backup'
$targetExe = Join-Path $installDir 'LxFluentBar.exe'
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
New-Item -ItemType Directory -Path $backupDir -Force | Out-Null

Get-Process LxFluentBar -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Copy-Item $srcExe $targetExe -Force

$shortcuts = @(
    @{ Path = 'C:\Users\Public\Desktop\LX Music.lnk'; Backup = 'desktop-LX Music.lnk.bak'; Label = '桌面快捷方式' },
    @{ Path = 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\LX Music.lnk'; Backup = 'startmenu-LX Music.lnk.bak'; Label = '开始菜单快捷方式' }
)

$ws = New-Object -ComObject WScript.Shell
$lxPath = $null
$lxIcon = $null

# 先尝试从 lxpath.txt 读取（重复安装时）
$cfgPath = Join-Path $installDir 'lxpath.txt'
if (Test-Path $cfgPath) {
    $p = (Get-Content $cfgPath -Raw).Trim()
    if ($p -and (Test-Path $p)) { $lxPath = $p }
}

# 从尚未被改写的快捷方式中解析洛雪本体路径与图标
foreach ($s in $shortcuts) {
    if (-not (Test-Path $s.Path)) { continue }
    $lnk = $ws.CreateShortcut($s.Path)
    if ($lnk.TargetPath -match 'lx-music-desktop\.exe$') {
        $lxPath = $lnk.TargetPath
        $lxIcon = $lnk.IconLocation
        break
    }
}

if (-not $lxPath) {
    $candidates = @(
        'C:\Program Files\lx-music-desktop\lx-music-desktop.exe',
        'C:\Program Files (x86)\lx-music-desktop\lx-music-desktop.exe'
    )
    foreach ($c in $candidates) { if (Test-Path $c) { $lxPath = $c; break } }
}
if (-not $lxPath) { throw '未找到洛雪音乐主程序 lx-music-desktop.exe' }
if (-not $lxIcon -or $lxIcon -notmatch '\.exe') { $lxIcon = "$lxPath,0" }

Set-Content -Path $cfgPath -Value $lxPath -Encoding UTF8

foreach ($s in $shortcuts) {
    if (-not (Test-Path $s.Path)) { Write-Output ("跳过（不存在）：" + $s.Path); continue }

    $backupPath = Join-Path $backupDir $s.Backup
    $lnk = $ws.CreateShortcut($s.Path)
    $alreadyOurs = $lnk.TargetPath -eq $targetExe
    if (-not $alreadyOurs -and -not (Test-Path $backupPath)) {
        Copy-Item $s.Path $backupPath -Force
    }

    $lnk.TargetPath = $targetExe
    $lnk.Arguments = '--with-lx'
    $lnk.WorkingDirectory = $installDir
    $lnk.IconLocation = $lxIcon
    $lnk.Description = '洛雪音乐（同时启动任务栏控制条）'
    $lnk.Save()
    Write-Output ("已改写" + $s.Label + "：" + $s.Path)
}

Write-Output ("洛雪主程序：" + $lxPath)
Write-Output ("已安装到：" + $targetExe)

Start-Process -FilePath $targetExe -ArgumentList '--with-lx'
Write-Output '控制条已启动。'

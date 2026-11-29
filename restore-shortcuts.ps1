$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA 'LxMusicFlyout'
$backupDir = Join-Path $installDir 'backup'

$shortcuts = @(
    @{ Path = 'C:\Users\Public\Desktop\LX Music.lnk'; Backup = 'desktop-LX Music.lnk.bak' },
    @{ Path = 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\LX Music.lnk'; Backup = 'startmenu-LX Music.lnk.bak' }
)

Get-Process LxFluentBar -ErrorAction SilentlyContinue | Stop-Process -Force

foreach ($s in $shortcuts) {
    $backupPath = Join-Path $backupDir $s.Backup
    if (Test-Path $backupPath) {
        Copy-Item $backupPath $s.Path -Force
        Write-Output ("已还原：" + $s.Path)
    }
}

Write-Output '快捷方式已还原为直接启动洛雪音乐。控制条程序仍保留在：'
Write-Output $installDir

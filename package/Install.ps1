# Hallow Doctor installer: copies the app to your user folder (no admin needed) and adds Start menu + Desktop shortcuts.
# The app itself runs as you; only its small helper asks for admin, when you click "Copy crash dumps".
$ErrorActionPreference = 'Stop'
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Doctor'
New-Item -ItemType Directory -Force $dest | Out-Null
$exe = Join-Path $dest 'HallowDoctor.exe'
# a running copy is asked to quit first (it says no while dumps are being copied or analysed)
if ((Get-Process HallowDoctor -ErrorAction SilentlyContinue) -and (Test-Path $exe)) {
    $r = & $exe --cmd quit
    if ($r -like 'error busy*') { Write-Host 'Hallow Doctor is copying or analysing crash dumps right now - run the installer again when it has finished.'; return }
    Start-Sleep -Seconds 2
}
Get-Process HallowDoctor -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 500
Copy-Item (Join-Path $PSScriptRoot 'HallowDoctor.exe') $dest -Force
Copy-Item (Join-Path $PSScriptRoot 'README.txt') $dest -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $PSScriptRoot 'Uninstall.ps1') $dest -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $PSScriptRoot 'FontAwesome-LICENSE.txt') $dest -Force -ErrorAction SilentlyContinue
# Windows Settings > Apps entry (per user, no admin)
$u = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowDoctor'
New-Item $u -Force | Out-Null
$ver = (Get-Item $exe).VersionInfo.FileVersion -replace '\.0\.0$', ''
$vals = @{ DisplayName = 'Hallow Doctor'; DisplayVersion = $ver; Publisher = 'Hallow'; DisplayIcon = $exe; InstallLocation = $dest
    UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$(Join-Path $dest 'Uninstall.ps1')`""
    URLInfoAbout = 'https://github.com/Dom428/hallow-doctor' }
foreach ($k in $vals.Keys) { Set-ItemProperty $u -Name $k -Value $vals[$k] }
Set-ItemProperty $u -Name NoModify -Value 1 -Type DWord; Set-ItemProperty $u -Name NoRepair -Value 1 -Type DWord
Set-ItemProperty $u -Name EstimatedSize -Value ([int]((Get-Item $exe).Length / 1KB)) -Type DWord
$w = New-Object -ComObject WScript.Shell
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) {
    $s = $w.CreateShortcut((Join-Path $dir 'Hallow Doctor.lnk'))
    $s.TargetPath = $exe; $s.WorkingDirectory = $dest; $s.Description = 'A crash and PC-health checkup in plain words'; $s.Save()
}
# v1.2: the background crash watcher (only if you turned it on) was stopped above - start it again
if ((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).'Hallow Doctor watch') { Start-Process $exe -ArgumentList '--watch' }
Start-Process $exe
Write-Host "Hallow Doctor is installed. It's in your Start menu and on your Desktop."

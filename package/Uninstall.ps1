# Hallow Doctor's own uninstaller (run from Windows Settings > Apps, or directly).
# Copied crash dumps, cdb's analysis and downloaded symbols (in %LOCALAPPDATA%\HallowDoctor) are kept unless you say so.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Doctor'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Doctor?`n`nKeep the copied crash dumps, their analysis and downloaded symbols (in %LOCALAPPDATA%\HallowDoctor)?`n`nYes = keep them, No = remove them too.", 'Uninstall Hallow Doctor', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
$exe = Join-Path $dest 'HallowDoctor.exe'
if ((Get-Process HallowDoctor -ErrorAction SilentlyContinue) -and (Test-Path $exe)) {
    $r = & $exe --cmd quit
    if ($r -like 'error busy*') { [System.Windows.Forms.MessageBox]::Show('Hallow Doctor is copying or analysing crash dumps right now. Try again when it has finished.', 'Hallow Doctor') | Out-Null; return }
    Start-Sleep -Seconds 2
}
Get-Process HallowDoctor -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 600
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Doctor.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowDoctor' -Recurse -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Hallow Doctor watch' -ErrorAction SilentlyContinue   # v1.2: the crash watcher's sign-in entry
Remove-Item (Join-Path $env:APPDATA 'HallowDoctor') -Recurse -Force -ErrorAction SilentlyContinue   # settings, status.json, crash reports, watch.json
if ($keep -eq 'No') { Remove-Item (Join-Path $env:LOCALAPPDATA 'HallowDoctor') -Recurse -Force -ErrorAction SilentlyContinue }
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Doctor is uninstalled.', 'Hallow Doctor') | Out-Null

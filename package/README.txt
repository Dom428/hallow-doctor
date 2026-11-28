HALLOW DOCTOR 1.1 - a crash and PC-health checkup in plain words

WHAT'S NEW IN 1.1
- A cleaner, calmer look matching Hallow Hub: text tabs along the top, borderless cards, quiet buttons, a slim status bar.

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

WHAT IT DOES
- CRASHES: every blue screen (with its code explained in plain words) and every unexpected shutdown without a dump ("power loss
  or hard freeze") from Windows' event log. App crashes too, if you turn them on.
- DUMPS: "Copy crash dumps" copies Windows' small crash dumps (C:\Windows\Minidump, admin-only) to Hallow Doctor's own folder -
  one admin prompt, the only one Hallow Doctor ever asks for. If Microsoft's Debugging Tools (cdb.exe) are installed, each dump is
  analysed: the code, the module it crashed in, the process, the failure bucket, the top of the stack and every driver that was
  loaded. Hallow Doctor never downloads cdb; it tells you how to get it.
- PATTERNS: which third-party drivers were loaded in EVERY crash, which only sometimes, which were installed just before the first
  crash - and a verdict in honest words ("likely", "possible", "weak hint").
- HEALTH: RAM speed vs rated speed (EXPO / XMP), Windows Memory Diagnostic's last result (and a button to schedule it), BIOS age,
  disk health (NVMe: temperature, wear, errors), hardware errors (WHEA), Reliability Monitor's score, recent driver installs.
- NEXT STEPS: a checklist from what was found. Driver Verifier is explained, never turned on.
- REPORT: plain text / Markdown to save or paste when you ask for help - user folders, your user name and the PC's name removed.

SAFE BY DESIGN
- It reads. It never changes drivers, services, the registry or BIOS settings, never turns on Driver Verifier, and never restarts
  the PC (the memory test is Windows' own tool; you choose when to restart).
- cdb runs read-only, at low priority, with a time limit. The first analysis may download Microsoft's public symbols (from
  Microsoft's symbol server, into Hallow Doctor's folder) - turn that off in Settings to stay offline.

PRIVACY
Everything stays on this PC. Other Hallow apps only see counts (blue screens, dumps, warnings) - never a driver, file, path or code.

UNINSTALL
Windows Settings > Apps > Hallow Doctor > Uninstall. You choose whether to keep the copied dumps and their analysis.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.

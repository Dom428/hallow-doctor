HALLOW DOCTOR 1.7 - a crash and PC-health checkup in plain words

WHAT'S NEW IN 1.7 - A NEW LOOK
- Neutral black or clean white, rounder corners, and the pages as icons in a slim bar on the left (hover for the name). A small
  number on an icon means something needs a look. Nothing else changed.

WHAT'S NEW IN 1.6 - DID IT HELP?
- DID IT HELP?: changed something to stop the crashes? Log it on the Crashes page - what, when (today or earlier) and which kind.
  Hallow Doctor counts the crashes before and since and tells you in plain words: "Too early to say" (with the date from which a
  quiet spell means something), "Looks like it helped" or "Still crashing after it - this wasn't the whole cause".
- It says so when it can't know: too few crashes before, or two changes with no crash between them. You can edit a change, mark it
  undone or remove it. The marks you made before are kept.
- Your changes are marked on the stability chart and listed in the report (personal details removed, like the rest).
- Everything stays on this PC, and Hallow Doctor never changes a device or driver itself.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

WHAT'S NEW IN 1.5 - STABILITY HISTORY AND A DRIVER LIST
- STABILITY HISTORY: the Crashes page shows Windows' own stability index (Reliability Monitor, 1-10) as a small chart right above
  the timeline, with every blue screen and hard shutdown marked on the same days - "Now 2.3 / 10, lowest 2.2 on 22 Mar. It dropped
  after each of the 5 crashes." If Windows has no stability data on this PC, it says so plainly.
- DRIVER LIST FOR FORUMS: "Include a driver list" on the Report page (off by default) adds an appendix with the third-party drivers
  (or all drivers, with a second switch): name, maker, version, date and whether it's signed. No device ids or serial numbers;
  device names people choose (a Bluetooth headset, a phone) become a plain kind, and your user name and the PC's name are removed.
- Both only read from Windows - no admin prompt, nothing changed.

WHAT'S NEW IN 1.4.1
- Fixed: closing the window (the X) could make Hallow Doctor crash and leave a crash report instead of quitting.

WHAT'S NEW IN 1.4 - WHAT WINDOWS NOTICED
- A new EVENT LOG tab: the errors and warnings Windows logged in the last 24 hours, 7 or 30 days, grouped and in plain words -
  "A USB device disconnected (40 times today)", "The service X keeps failing to start (12 times)", "Disk 1 reported a bad block".
  Each line says what it means and what you can do, links to the Crashes, Health or Patterns page when that helps, and marks the
  things Windows logs all the time as harmless. Click a line for the full message and every time it happened. Filters: important
  only / everything, and a search. "Export summary..." saves a plain-text summary where you choose.
- It only reads the event logs - it never clears or changes them - and the messages stay in the window (other Hallow apps only
  see counts).

WHAT'S NEW IN 1.3.1
- Hallow Doctor's own dialogs: questions like "Remove this mark?", "Copy the memory dump?" or "Close while dumps are being
  analysed?" open inside Hallow Doctor's window in its own look, instead of a plain Windows box. The buttons say what they do
  (Remove mark / Keep it), the risky one is red, Enter picks the safe choice and Esc steps back. Same questions, same answers.

WHAT'S NEW IN 1.3
- MORE FROM THE DEBUGGER: each dump also gets the blamed driver's version, build date and maker, and - when the usual analysis
  only shows the blue screen's own stack - the stack of the thread that actually crashed. "Read more details" adds it to dumps
  analysed before.
- DRIVER AGE: third-party drivers seen in your crashes show their date; drivers more than 3 years old are marked "Old driver".
- ANTI-CHEAT is named as anti-cheat and shown for information only. Hallow Doctor never removes, disables or touches anti-cheat
  or game files.
- HARDWARE ERRORS (WHEA) IN PLAIN WORDS: which processor core, memory module or PCI Express device reported them, and whether
  they were corrected or fatal.
- SATA SMART: "Read SATA SMART" on the Health page shows reallocated, pending and uncorrectable sectors (one admin prompt, only
  when you click; it only reads).
- MEMORY DUMP: if there are no small crash dumps but Windows kept a big memory dump (C:\Windows\MEMORY.DMP), Hallow Doctor offers
  to copy it - it shows the size and warns first, and copies only when you click. Keep that file on your PC; never share it.

WHAT'S NEW IN 1.2.2
- Update prompts show the full version number (e.g. v1.4.1).

WHAT'S NEW IN 1.2.1 - CLEANER WORDING
- Cleaner wording: Hallow's own names on everyday screens; what powers it is under Settings > About

WHAT'S NEW IN 1.2
- WATCH MODE (Settings, off by default): a small helper with no window and no tray icon starts when you sign in. After a crash it
  shows one quiet notification ("Your PC crashed at 14:32 - analyse it?") once you're back in Windows - never during a full-screen
  game. Clicking it opens Hallow Doctor on that crash with "Copy and analyse the new dump" (one admin prompt, as before).
- THE NEW CRASH, COMPARED: same code as before? the same driver on the stack again? drivers installed since the previous crash?
  The verdict on the Patterns page is updated with the answer.
- BEFORE / AFTER: mark a change ("EXPO off", "removed the emulator") on the timeline and see the crash-free days since.
- A crash-free streak on the Crashes page. Reports also leave out account SIDs.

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
  one admin prompt, only when you click (Hallow Doctor also asks for admin only when you click "Read SATA SMART" or copy the
  memory dump). If Microsoft's Debugging Tools (cdb.exe) are installed, each dump is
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
Windows Settings > Apps > Hallow Doctor > Uninstall. You choose whether to keep the copied dumps and their analysis. The watch-mode
sign-in entry is removed too.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.

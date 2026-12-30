# Hallow Doctor

A crash and PC-health checkup in plain words. It turns the by-hand blue-screen investigation - event log 1001 / 41 / 6008, WHEA,
minidumps, `cdb -z dump -c "!analyze -v"`, `lm n` across every dump, recent kernel driver installs, Windows Memory Diagnostic, BIOS
and RAM speed - into one window, and says what the crashes have in common.

Part of the Hallow family: a normal window (no tray icon), C# 5 / WPF on .NET Framework 4.8, built with the compiler that ships with
Windows. Optional (off by default): a small background crash watcher with no window and no tray icon.

## What's new in 1.7: a new look

- Neutral black or clean white, rounder corners, and the pages as icons in a slim bar on the left (hover for the name), Settings at its
  bottom. A small number on an icon means something needs a look: a health warning, the event log, open steps. Nothing else changed.

## What's new in 1.6: "Did it help?"

- **Did it help?** (a card on the Crashes page, under the stability chart) - log what you changed to stop the crashes: a short text,
  when (empty = now, or an earlier date such as *19 Mar 2026 10:00* or *yesterday 18:00*) and, if you like, the kind (driver, device,
  Windows update, BIOS or RAM, hardware, other). Edit it, mark it undone (with a date) or remove it. The marks from 1.2 - 1.5 are kept.
- For each change: the crashes in the same number of days before it, the crashes since, the days without one now, and a **verdict in
  plain words** from how often the PC crashed before - *"Too early to say - at your old rate a quiet spell this long happens by chance
  about 1 in 3 times. If there's still no crash on 9 Jun, it means something"*, *"Looks like it helped"*, *"Still crashing after it -
  this wasn't the whole cause"*, *"Fewer crashes, but not gone"*, *"A different crash since"* (compared by code and driver).
- It says so when it can't know: too few crashes before, records that don't reach back far enough, or **two changes with no crash
  between them** (it can't tell which one helped). For an undone change it compares the time with it and without it. Days on which
  Windows' Reliability Monitor recorded nothing (the PC was probably off) aren't counted, where that data is complete.
- Your changes are marked on the stability chart (a diamond) and the report lists them with their verdicts, scrubbed like the rest.
- Kept only on this PC in `changes.json`, saved in one step with the version before it as `.bak`; a damaged file is set aside and you're
  told. Hallow Doctor only compares - it never changes a device, driver or Driver Verifier setting.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

## What's new in 1.5: stability history and a driver list for forums

- **Reliability Monitor history**: a small chart on the Crashes page, right above the timeline - Windows' own stability index
  (1-10, `Win32_ReliabilityStabilityMetrics`: `SystemStabilityIndex` + `TimeGenerated`) for the same period as the timeline (30 / 90 /
  180 / 365 days), one point per day (the day's lowest value), with every blue screen (red) and hard shutdown (amber) marked on the
  same time axis - two crashes too close to tell apart share one dot (red with an amber ring when it's both). Under it, in words:
  *"Now 2.3 / 10, lowest 2.2 on 22 Mar 2026. It dropped after each of the 5 crashes."* Read only, no admin. When Windows' Reliability
  Analysis task has no data, it says so plainly instead of drawing an empty chart (the Health page too); days without data break the
  line. The report's Health section gets the same sentence.
- **Report: an optional driver list** (*Include a driver list* on the Report page, off by default) - an appendix at the end for forums
  that ask for one: **third-party drivers only** by default, *All drivers, Windows' own too* as a second switch. Each line: name,
  provider, version, date, signed yes / no; the same driver on several devices is one line with a count. Read only from
  `Win32_PnPSignedDriver` (no admin), off the window's thread, only while the switch is on. **No personal data**: never a device id,
  hardware id, serial number or INF; names people choose (a Bluetooth headset, a phone, a printer queue, anything with *"'s"*) become a
  plain kind (*"Bluetooth device"*), MAC addresses and serial-like strings are taken out, and the report's usual scrubbing removes your
  user name and the PC's name. New settings (off, older settings files load fine): `ReportDriverList`, `ReportAllDrivers`.

## What's new in 1.4.1

- **Fixed: a crash on quit.** Closing the window called Quit while WPF was still closing it, and Quit closed the window again ("Cannot ... Close ... while a Window is closing"). Quit now runs right after the close, and a test closes the window the way the X does.

## What's new in 1.4: what Windows noticed (the Event log tab)

A new **Event log** tab, *"What Windows noticed"*: the errors and warnings Windows' event logs collected in the last **24 hours / 7
days / 30 days**, grouped and in plain words - critical first, then errors, then warnings.

- **Read**: System and Application, plus the device, driver and Windows Update logs where they exist
  (`Kernel-PnP/Configuration`, `DriverFrameworks-UserMode/Operational` - also its "device unplugged" notes -
  `WindowsUpdateClient/Operational`). Kernel-Power, Disk, storahci / stornvme, WHEA, Kernel-PnP, Service Control Manager,
  Application Error / Hang and Windows Update come with System / Application. Read only, off the window's thread, newest first,
  at most 6,000 events per main log (1,500 for the others); **F5 / Refresh reads only what's new** since the last read (a longer
  range, or a log that was cleared, is read again from the start).
- **Grouped**: repeated events (same source + id + what it's about - a service, an app, a disk - or, for events it doesn't know,
  similar text with numbers / GUIDs / hex taken out) become one line with a count and the first / last time: *"A USB device
  disconnected (40 times today)"*, *"The service Contoso Updater keeps failing to start (12 times)"*, *"photoeditor.exe stopped
  responding (3 times)"*, *"Disk 1 reported a bad block"*, *"Unexpected shutdown"*. The same event in two logs counts once.
- **Explained offline**: a built-in table of 151 common source / id pairs - what it means and what you can do, with a link to the
  Crashes, Health or Patterns (drivers) page when that helps - and **"Harmless - Windows logs this often"** for the known noise
  (DistributedCOM 10016, Schannel 36887, time sync, Kernel-PnP 219 ...). Events it doesn't know say so and show Windows' text.
- **Click a line** for the details: what it means, what you can do, the source, the newest raw message and every time it happened
  (a line per day).
- **Filters**: *Important only* (default: hides known noise and minor warnings it doesn't know) / *Everything*, and a search over
  titles, names, sources, ids and messages.
- **Export summary...** saves a plain-text summary where you choose (Save as - never uploaded, never automatic); only the first
  line of each message, with user folders, your user name and the PC's name removed.
- **Privacy**: messages can hold user names and paths - they're shown in this window only. status.json and the pipe get counts:
  `eventLogRead`, `eventLogGroups`, `eventLogImportant`. Hallow Doctor never clears or writes an event log.
- New settings (safe defaults, older settings files load fine): `NoticedDays` (7) and `NoticedEverything` (off). Pipe: `open
  events`, and *What Windows noticed* in `menu`.

## New in 1.3.1: Hallow Doctor's own dialogs

Every question and note that used to open a plain Windows message box - copy the memory dump, open Windows Memory Diagnostic,
remove a mark, install an update (or "update when the dumps are done"), close while dumps are copied or analysed - now opens in
Hallow Doctor's own dialog: a card on a dimmed layer inside the window, in its light or dark look (a small window of its own when
it's asked from the family link with no Doctor window). The buttons say what they do (*Remove mark* / *Keep it*, *Close anyway* /
*Keep running*, *Copy the dump* / *Cancel*), the destructive one is red, the safe choice is focused so Enter never does the risky
thing, Esc steps back, and it stays put while the page redraws for progress. Same questions at the same moments, same answers.

## What's new in 1.3

- **More from cdb**: after `!analyze -v`, a second, smaller read-only pass per dump: `lmvm <blamed module>` (its version, build
  date and company - "pshield.sys: from PacketShield Software, version 4.12.0.3, built 2 Jun 2025"; a reproducible-build hash is
  said to be one, not shown as a date), and when `!analyze` only showed the blue screen's own stack (`KeBugCheckEx` on top, no
  `.cxr` / `.trap`): `!thread` (the faulting thread's own stack, process and processor) and `.cxr` / `.trap` + `kn` on the saved
  context `!analyze` names (or that 0x7E / 0x3B / 0x8E carry in their parameters). Module names and addresses are checked before
  they go on cdb's command line. Third-party code found there counts as "on the stack" for the pattern finder. Cached as
  `analysis\<dump>.more.txt`; dumps analysed by 1.2 get it with *Read more details* on the Dumps page. Shown on the dump's details
  ("More from the debugger") and in the report.
- **Driver age**: third-party drivers seen in the crashes (loaded, unloaded or on the stack, still on this PC) get their date and
  version - the driver package's own `DriverVer` from the DriverStore (the date Device Manager shows), else the file's version and
  date. Dated more than 3 years ago = **Old driver** (a chip on Patterns, a *Driver age* card, a "look for newer versions" step,
  a table in the report). Read only.
- **Anti-cheat is named as anti-cheat and is information only**: no "remove or update" step and no *Open in Hallow Uninstall* for
  it - Hallow Doctor never removes, disables or touches anti-cheat or game files (it's still left out of Driver Verifier).
- **WHEA details**: each WHEA-Logger event's raw error record (UEFI CPER) is decoded: processor core (APIC id) and the kind of
  error (cache / TLB / bus / internal), memory module / bank and the kind (single-bit ECC ...), PCI Express device (bus / device /
  function, vendor, "graphics card" / "NVMe drive" / root port), and corrected vs fatal from the record itself. Events without a
  record fall back to their named fields (ApicId, MCABank, Bus / VendorID). The Health page, the hardware verdict, the step and
  the report say it in plain words ("All the processor errors came from one core (APIC id 6) ... an undervolt / Curve Optimizer
  value, PBO or a CPU overclock").
- **SATA SMART** (opt-in, admin): *Read SATA SMART...* on the Health page starts the elevated helper with its **second task**,
  `read-sata-smart` (one UAC prompt, only when you click): reallocated, pending and uncorrectable sectors, reported uncorrectable
  and cable (CRC) errors, temperature and power-on hours from WMI `root\wmi` `MSStorageDriver_FailurePredictData` / `...Status`.
  It only reads. Kept in `%LOCALAPPDATA%\HallowDoctor\smart.json` (model names and counters only); a drive with bad sectors gets a
  "back up" step.
- **Kernel / full memory dump**: when no small dumps are copied and `C:\Windows\MEMORY.DMP` exists, the Dumps page (and Next
  steps) offer to copy it, with its size, the free space it needs and a warning that it holds everything that was in memory (keep
  it on this PC, never share it). It is copied only after you click and confirm - the helper's **third task**, `copy-memory-dump`
  (needs its size + 1 GB free; named `MEMORY-<yyMMdd-HHmm>.dmp`) - then analysed like the others.
- No new settings; settings files, pipe commands and status.json fields are unchanged.

## New in 1.2.2: full version numbers

Update prompts show the full version number (e.g. v1.4.1).

## New in 1.2.1: cleaner wording

Cleaner wording: Hallow's own names on everyday screens; what powers it is under Settings > About.

## What's new in 1.2

- **Watch mode** (Settings > *Watch for new crashes*, off by default): `HallowDoctor.exe --watch` starts when you sign in (a per-user
  `HKCU\...\Run` entry named *Hallow Doctor watch*, removed when you turn it off or uninstall). It notices a new crash event in the
  System log (1001 BugCheck / 41 Kernel-Power / 6008) with `EventLogWatcher` - plus a catch-up read at start, since those events
  are written while Windows starts again - and shows **one** quiet notification in the corner: *"Your PC crashed yesterday at 02:38
  - analyse it?"*. It waits until the restart's events have settled (WER's late 1001 is folded into the same notice), gives the
  sign-in 45 seconds, and **never shows anything during a full-screen game or presentation** (Windows' "busy / D3D full screen /
  presentation" state, or a window covering its monitor) - it just waits. It never takes focus and closes by itself after 3
  minutes; the crash then waits in the app. Clicking it opens Hallow Doctor on the new crash (pipe `open new`, or a fresh start).
  The watcher only reads the event log; it never asks for admin.
- **The new crash, compared**: a card on top of the Crashes page with *Copy and analyse the new dump* (the same one-UAC helper flow;
  only *Analyse* if it's already copied) and what changed since the earlier crashes: the same bugcheck code or a new one, the same
  third-party driver on the stack again (or Windows' own code again, in a new place), drivers loaded for the first time, kernel
  drivers installed or updated since the previous crash (7045), and whether it came after a change you marked. The top verdict on
  the Patterns page gets one sentence about the newest crash, and the Patterns page and the report get the full comparison.
- **Before / after**: mark a change ("EXPO off", "removed the emulator") - it goes on the timeline with today's date and shows
  "No crash since - 4 crash-free days" or "2 crashes since". Removing a mark asks first.
- **Crash-free streak**: the third tile on the Crashes page shows the days since the last crash and the longest gap; the report
  says it too.
- Reports also scrub account SIDs (`S-1-5-21-...`, `S-1-12-1-...`). status.json gains `watching`, `newCrash`, `crashFreeDays`,
  `changesMarked` (counts and flags only).

## What's new in 1.1

- A cleaner, calmer look matching Hallow Hub: text tabs along the top instead of the sidebar (Settings behind the gear), borderless
  cards, muted section labels, quiet ghost buttons with one accent action per page, and a slim status bar. Same features, settings,
  pipe commands and status.json.

## Features

- **Crashes** - a timeline of blue screens (event 1001: code + 4 parameters + dump file; event 41's code as a fallback) and
  unexpected shutdowns (41 / 6008 with no bugcheck: *"No dump: power loss or hard freeze"*, or *"power button held"* when 41 says
  so). The events of one restart become one incident. Each code is explained from a built-in table (0x0A, 0x19, 0x1A, 0x1E, 0x24,
  0x3B, 0x4E, 0x50, 0x7A, 0x7B, 0x7E, 0x7F, 0x8E, 0x9F, 0xA0, 0xBE, 0xC2, 0xC4, 0xC5, 0xD1, 0xE2, 0xED, 0xEF, 0xF4, 0xFC, 0x101,
  0x109, 0x116, 0x117, 0x119, 0x124, 0x133, 0x139, 0x13A, 0x154; `0x1000007E`-style codes are normalised). App crashes
  (Application 1000) are optional. Since 1.5 a small chart of Windows' stability index sits above the timeline, the crashes marked
  on the same days. Since 1.6 *Did it help?* gives each change you log a before / after count and a verdict.
- **Dumps** - *Copy crash dumps* copies `C:\Windows\Minidump\*.dmp` to `%LOCALAPPDATA%\HallowDoctor\dumps` through the elevated
  helper (one UAC prompt, only when you click). If `cdb.exe` (Windows SDK Debugging Tools) is installed, each dump is analysed:
  `cdb -z <dump> -y <symbols> -c "!analyze -v; .echo HALLOW_LM_BEGIN; lm n; .echo HALLOW_LM_END; q"` - read only, below-normal
  priority, a time limit (5 min, 15 with symbol download), stdin closed. Extracted: `BUGCHECK_CODE`, the bugcheck name and
  parameters, `MODULE_NAME` / `IMAGE_NAME` / `IMAGE_VERSION`, `SYMBOL_NAME`, `FAILURE_BUCKET_ID`, `PROCESS_NAME`, the top of
  `STACK_TEXT`, the crash time, every loaded module and the recently unloaded ones. cdb's output is cached per dump in
  `%LOCALAPPDATA%\HallowDoctor\analysis`. Without cdb, the page explains how to get it (winget command to copy, or the SDK
  installer) - Hallow Doctor downloads nothing itself.
- **Symbols** - with *Let cdb download Microsoft's public symbols* on (default), the symbol path is
  `srv*%LOCALAPPDATA%\HallowDoctor\symbols*https://msdl.microsoft.com/download/symbols` (first analysis only; a few hundred MB). Off:
  local stores only, no network - module names (what the pattern finder needs) still work, function names may be missing. An
  existing WinDbg cache (`C:\ProgramData\Dbg\sym`) is used as an extra local store.
- **Windows vs third-party** - a built-in list of Windows' inbox kernel modules (also matching the 12-character truncated names
  of the unloaded list), then the file on this PC (System32\drivers, System32, DriverStore): company name and embedded Authenticode
  signer ("Microsoft" in the version info but signed by someone else = third-party). Not found = third-party, "not on this PC any
  more". Known drivers get a vendor and a kind with a risk weight: emulator hypervisors (BlueStacks, LDPlayer, VirtualBox, VMware
  ...), anti-cheat (ACE, EAC, BattlEye, Vanguard, Denuvo, Ricochet ...), VPN / network filters (NordVPN, WireGuard / Wintun,
  OpenVPN TAP / DCO, WinDivert ...), low-level hardware access (WinRing0, RTCore64, ASUS / Gigabyte / MSI I/O ...), security
  filters, virtual audio, graphics, network adapters, chipset.
- **Patterns** - across all analysed dumps: third-party drivers loaded in **every** crash, **only sometimes**, **recently unloaded
  in every crash** (anti-cheat that comes and goes with a game), on the **crashing stack** / faulting, and kernel drivers
  **installed in the 2 weeks before the first crash** (System 7045). Verdicts, ranked, each "Likely" / "Possible" / "Weak hint":
  - *The hardware reported errors -> hardware* (fatal WHEA or 0x124; corrected WHEA only = weaker)
  - *The same third-party driver is on the stack -> that driver*
  - *Corruption in Windows' own code across different places -> RAM or a driver* - with the drivers to look at first and an honest
    note about a passed memory test
  - *Unexpected shutdowns without a dump -> power or a hard freeze*
  - *Kernel drivers installed shortly before the first crash* (timing alone proves nothing)
- **Health** - RAM: sticks, configured vs rated speed (rated read from the part number: G.Skill, Corsair, Kingston, Crucial,
  TeamGroup, ADATA) with an EXPO / XMP hint; Windows Memory Diagnostic's last result (MemoryDiagnostics-Results 1101 / 1201) and
  *Schedule memory test*; BIOS version / date / board (old = more than a year); disks (MSFT_PhysicalDisk health; reliability counters
  where readable; NVMe's own SMART / health log: temperature, % used, spare, media errors, power-on hours, unsafe shutdowns); WHEA
  errors; Reliability Monitor's stability index; kernel drivers installed in the last 30 days.
- **Event log** (1.4) - *What Windows noticed*: errors and warnings from System, Application and a few device / driver / update
  logs, grouped (count, first / last time), explained from a built-in table of 151 source / id pairs, known noise marked harmless,
  filters (24 hours / 7 / 30 days, important only / everything, search), a plain-text export you save yourself. Read only.
- **Next steps** - a checklist from the findings: copy / analyse dumps, get cdb, remove or update each suspect driver (*Open in
  Hallow Uninstall* when it's installed; a suspect that's already gone is ticked), test the RAM, EXPO / XMP, update an old BIOS,
  hardware settings for WHEA, back up a failing disk, power for hard shutdowns, clean-install a graphics driver on the stack,
  **Driver Verifier as text only** (with this PC's installed suspects filled in, anti-cheat left out, and `verifier /reset`), and
  "change one thing at a time".
- **Report** - Markdown / plain text to save or copy: summary, timeline, each dump's analysis, verdicts and driver tables, health,
  the checklist; since 1.5 the stability history in words and, if you switch it on, a driver-list appendix (third-party only, or all).
  User folders, the user name, the PC's name, UNC paths, account SIDs and e-mail addresses are scrubbed.

## What needs admin, and why

| What | Admin? | Why |
|---|---|---|
| Event logs (System, Application; 1.4 also Kernel-PnP / DriverFrameworks / Windows Update logs) | no | readable by every user (a log that isn't, is skipped with a note) |
| Copying `C:\Windows\Minidump\*.dmp` | **yes - one UAC prompt, only when you click** | the folder is readable by administrators only |
| Running cdb on the copies | no | they're in your own folder |
| BIOS, RAM, disk health, NVMe health log, stability index | no | WMI / a query-only disk handle |
| Stability history (1.5), the report's driver list (1.5, `Win32_PnPSignedDriver`) | no | WMI, read only; the driver list only while its switch is on |
| SATA SMART (reallocated / pending / uncorrectable sectors, 1.3) | **yes - one UAC prompt, only when you click** *Read SATA SMART* | `MSStorageDriver_FailurePredictData` is readable by administrators only; the helper's second task |
| Copying `C:\Windows\MEMORY.DMP` (1.3) | **yes - one UAC prompt, only when you click and confirm** | admin-only like the minidumps; offered only when there are no small dumps; the helper's third task |
| `MSFT_StorageReliabilityCounter` (SATA temperature / wear) | yes | Windows only lets administrators read it; Hallow Doctor shows "needs admin" instead of asking (run it as administrator to see them) |
| Windows Memory Diagnostic | Windows asks | it's Windows' own `mdsched.exe`; you then choose "restart now" or "next time" |

**The elevated helper** (`HallowDoctor.exe --helper <plan.json> <sha256>`, started with `runas`): it accepts a task list only from
`%LOCALAPPDATA%\HallowDoctor\plans`, only if its SHA-256 matches the hash on its command line, and knows exactly three tasks
(each plan holds the one you clicked): `copy-minidumps`, since 1.3 `read-sata-smart` (reads SMART tables, writes nothing but its
result) and `copy-memory-dump` (`%WINDIR%\MEMORY.DMP` only, the same junction / overwrite / `.part` rules, refused without its size
+ 1 GB free). For `copy-minidumps`: It works out both folders itself (the list can't redirect them), copies only `*.dmp` files directly inside
`%WINDIR%\Minidump` with plain names (no subfolders, no links), refuses a destination that's a junction, never overwrites a
different file, deletes nothing (only its own unfinished `.part`), and writes `<plan>.result.json`. The app removes the plan and
result afterwards. If Hallow Doctor already runs as administrator, it copies directly without the helper. Over-the-shoulder
elevation with a *different* admin account isn't supported (that account's `%LOCALAPPDATA%` differs; the helper refuses).

## Family

- Pipe `HallowFamily.Doctor.<user>` (this user only, never the network) and `HallowDoctor.exe --cmd <line>`: `ping`, `status`,
  `open [crashes|dumps|patterns|health|events|steps|report|settings|new]` (`new` = Crashes with the watcher's new crash, 1.2), `menu`
  (with *New crash* while one waits), `invoke <id>` (the pages + `refresh`), `quit` (refused with
  `error busy` while dumps are copied or analysed).
- `status.json` in `%APPDATA%\HallowDoctor`: counts and states only - `blueScreens`, `unexpectedShutdowns`, `daysBack`,
  `lastBlueScreen`, `dumpsCopied`, `dumpsAnalysed`, `cdbInstalled`, `suspectDrivers`, `verdict` (`windows-own` / `same-driver` /
  `hardware` / `power` / `recent` / `none`), `confidence`, `wheaErrors`, `memTest` (`pass` / `fail` / `none`), `healthWarnings`,
  `openSteps`, `loading`, `busy`, `look`, `lastCrash`, since 1.2 `watching`, `newCrash`, `crashFreeDays`, `changesMarked`, and
  since 1.4 `eventLogRead`, `eventLogGroups`, `eventLogImportant`. Never a driver, dump, code, path, name, event message or the
  text of a change you logged. `changes.json` (same folder, 1.6) holds those changes; no other Hallow app reads it. `watch.json` (same folder) holds the watcher's times only.
- `theme.json` light / dark + the Hallow accent (own accent: sky blue `#8EC5F2`); crash reports in `%APPDATA%\HallowDoctor\crashes`
  with paths and registry keys scrubbed; updates from GitHub releases of `Dom428/hallow-doctor` (asks first, checks SHA-256).
- Per-monitor DPI v2 manifest (`asInvoker`); icons from the siblings' `Icons.g.cs` (`tools\gen-icons.ps1`); app icon
  `tools\make-icon.ps1`.

**What Hallow Hub needs** (not done here): add `"Doctor"` to `Family.Newer` and `Family.Windowed` (no tray; it starts with its window),
the FamilyPage icon `stethoscope` (or `heart-pulse`), the description "A crash and PC-health checkup in plain words", the status fields
`running b, blueScreens n, unexpectedShutdowns n, dumpsAnalysed n, verdict s, openSteps n, busy b` (a card could show "4 blue screens -
likely RAM or a driver"), and `Doctor` in `WithSettings` (its pipe takes `open settings`).

**What Hallow Setup needs**: a `HallowApp { Name = "Doctor", Icon = "stethoscope", Desc = "A crash and PC-health checkup in plain
words - blue screens explained, dumps analysed, patterns found" }`, `NoTray` true (windowed). Its uninstall should ask `--cmd quit`
first and, on `error busy`, tell the user to wait. Exe: `%LOCALAPPDATA%\Programs\Hallow Doctor\HallowDoctor.exe`. Its own
uninstaller asks whether to keep the copied dumps / analysis / symbols (`%LOCALAPPDATA%\HallowDoctor`). Hallow Doctor's *Open in
Hallow Uninstall* looks for `%LOCALAPPDATA%\Programs\Hallow Uninstall\HallowUninstall.exe` and talks to its pipe (`open installed`).

## Honest limits

- **It's not WinDbg.** It runs `!analyze -v` and `lm n`, then (1.3) `lmvm`, `!thread` and one `.cxr` / `.trap` + `kn`, and reads
  what they print. No pool / memory inspection, no walking every thread, no driver-verifier triage. A kernel / full memory dump is
  only offered when there are no small dumps; a minidump often lacks the blamed module's version resource ("maker not in the dump").
- **Driver age** is the date the maker put on the driver package (or the file's date); some makers re-date old code, so a recent date
  doesn't prove new code. WHEA's APIC id is the processor's own numbering, not always Task Manager's CPU number.
  `!analyze`'s "faulting module" is where the crash was *noticed*, which for memory corruption is usually not the culprit.
- **Verdicts are patterns, not proof.** "Loaded in every crash" is true of dozens of drivers on most PCs; the risk categories order
  them by how often that *kind* of driver causes trouble, not by evidence against that specific driver. Two or three crashes are a
  small sample.
- **RAM rated speed** comes from part-number patterns of common brands; other sticks show "can't tell". Windows Memory Diagnostic is
  a basic test - Hallow Doctor says so.
- **SATA / USB disk temperature and wear** need admin (reliability counters); NVMe's own log doesn't. SATA SMART is read only when
  you click (admin); USB drives usually don't pass SMART through. Matching a SMART entry to its disk is by model name.
- **cdb** must be installed by you (Windows SDK > Debugging Tools for Windows). The Store's WinDbg app has no usable `cdb.exe` path.
  With symbol download on, cdb contacts Microsoft's symbol server the first time.
- **Event log retention**: if Windows was reinstalled or the System log was cleared / wrapped, older crashes are gone.
- **Stability history** (1.5) is only what Windows' Reliability Analysis task kept, as far back as it kept it (sometimes nothing); the chart
  shows the lowest value of each day, so a crash's dip shows on the day after when it came late at night. The index is Windows' own
  weighting of failures, not a measurement of the hardware.
- **Did it help?** (1.6) is arithmetic, not proof: it takes the crashes before a change as your PC's usual rate and asks how often luck
  alone would give the same quiet spell (under 1 in 20 = "looks like it helped"). Crashes within 12 hours count as one spell. Playing
  less, or using the PC differently, can look like a fix; crashes older than the period in Settings aren't counted.
- **The driver list** (1.5) calls a driver third-party when its provider isn't Microsoft; a maker's driver shipped through Windows
  Update still counts as third-party. Personal device names are recognised by kind and wording - check the list before you post it.
- **The Event log tab's words** are general explanations of what that source / id usually means, not a diagnosis of this PC; a
  busy log is capped at its newest 6,000 events. Device unplugs are only seen for devices whose driver logs to DriverFrameworks
  (many USB devices, not all), and only when that log is on.
- Windows writes minidumps only when *Startup and Recovery* is set to keep them; a hard power loss writes nothing.

## Build and test

```
.\build.ps1            # HallowDoctor.exe
.\build.ps1 -Tests     # + tests\DoctorTests.exe
tests\DoctorTests.exe  # runs in %TEMP%\HallowDoctorTest<pid> (HALLOW_DOCTOR_TESTDIR); never asks for admin
HallowDoctor.exe --snap snaps   # PNGs of every page, dark + light, 1200 / 880 px, from a made-up PC
HallowDoctor.exe --probe        # developer check: read-only counts and codes from this PC
```

Tests cover the bugcheck table, event parsing (made-up System-log events in the exact XML format Windows writes, plus 1001 legacy /
no-dump variants, 41 with the power button, 6008 binary and localized text, WHEA, app crashes), cdb output parsing (four made-up
`!analyze -v` + `lm n` outputs in cdb's exact layout - `tests\fixtures`), Windows-vs-third-party classification, the pattern finder on
the four made-up crashes (a fictional emulator hypervisor, anti-cheat and VPN drivers in every crash; "Windows' own code" verdict),
health parsers, next steps, report scrubbing, the helper protocol (test mode, fake Minidump, tampered / outside / unknown task lists
refused), pipe / status (counts only), and since 1.2 the watcher (made-up events through a fake source: starting point, settling,
sign-in calm, full-screen game, one notice, WER's late 1001 folded in, "1 more since"; the sign-in entry is a file in the test
folder, never the registry), the comparison (fixtures and made-up dumps: same / new code, same driver on the stack again, new
drivers, marks), streaks, before / after marks, 1.1 settings files and SID scrubbing, and since 1.3 the second cdb pass (made-up
`lmvm` / `!thread` / `.cxr` + `kn` output in `tests\fixtures\dump5.more.txt`, the bugcheck-stack check, unsafe module names refused),
driver age (INF DriverVer, old drivers, anti-cheat information only), WHEA records built byte by byte in CPER layout (processor /
memory / PCIe, fatal vs corrected, named-field fallback, broken records), SATA SMART through the helper (made-up drives from a
file in the test folder, no admin prompt) and the memory-dump copy (a fake `MEMORY.DMP` in the test folder), and since 1.3.1 Hallow Doctor's own dialog (no message box left in `src` or the exe; a mark removed only after *Remove mark*; Keep it / Esc / Enter change nothing; the page redrawing while it asks; closing while busy answered *Keep running*, and closing again while it asks), and since 1.4 the Event log tab (made-up
EventRecord-like entries through a fake source - the real logs are never read in tests: grouping per service / app / disk and by
similar text, counts and first / last times, the same event in two logs counted once, notes left out, the explanation table and its
noise, the filters and search, incremental reads / a longer range / a cleared log / the per-log cap, the scrubbed export, reading off
the window's thread, status.json with counts only, older settings files), and since 1.5 the stability history (made-up rows: parsing, one point per day, the words, "no data", the chart layout - points, marks on the same axis, shared marks, gaps, dates - the view drawn off screen, the Crashes page) and the driver list (made-up `Win32_PnPSignedDriver` rows: third-party vs Windows' own, grouping, personal names / MACs / serial-like strings taken out, no ids in the appendix, scrubbing, the switches and settings), and since 1.6 "Did it help?" (the chance arithmetic, every verdict on made-up crashes, few / no crashes before, two changes at once, undone changes, short records, days the PC was off, same or another cause, typed dates, `changes.json` saved in one step / damaged / locked / from a newer version, the page, the chart marks, the report scrubbed). The fixtures describe an invented PC: every third-party driver (VirtuaBox, GuardRail,
PacketShield, TunnelLink, EchoWave, Keyline Gear), time, address and path is fictional.

An optional live check runs cdb read-only on a real dump with local symbols only. It is off by default and never part of the normal
run; turn it on for one run by naming a dump: `set HALLOW_DOCTOR_LIVE_DUMP=C:\path\to\some.dmp` then `tests\DoctorTests.exe`.

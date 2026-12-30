# Hallow Doctor - roadmap

## 1.7 (this version)
- A new look (Graphite): neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (`Rail.cs`, hover
  for the name) with badges only for what needs a look. No change in what it does.

## 1.6
- ~~**"Did it help?"**~~ - done: log a change (text, date, kind; edit, undo, remove), crashes before and since, a verdict from the old
  crash rate and the date from which a quiet spell means something; marked on the stability chart and listed in the report.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

## 1.5
- ~~**Reliability Monitor history**~~ - done: the stability index over the timeline's period as a small chart above the crash
  timeline (one point per day, the day's lowest), blue screens / hard shutdowns marked on the same time axis, in words under it and in
  the report; "no data" said plainly when Windows' Reliability Analysis task has none. Read only (WMI), no admin.
- ~~Report: an optional "include driver list" appendix~~ - done: off by default; third-party drivers only, or all with a second
  switch; name, provider, version, date, signed yes / no; read only from `Win32_PnPSignedDriver`; no ids, serials, personal device
  names, user name or PC name.

## 1.4
- **Event log tab - "What Windows noticed"**: errors and warnings from System, Application and the Kernel-PnP / DriverFrameworks /
  Windows Update logs for 24 hours / 7 / 30 days, grouped (same source + id + service / app / disk, or similar text) with counts and
  first / last times; a built-in offline table of 151 source / id pairs in plain words with "what you can do", links to Crashes /
  Health / Patterns and "harmless" for known noise; details per line (raw message, every time); important only / everything and a
  search; a plain-text export you save yourself. Read only, off the UI thread, incremental refresh, capped per log; status.json and
  the pipe get counts only.

## 1.3.1
- Hallow Doctor's own dialog (`HallowDialog.cs`) in place of every Windows message box: a card on a dimmed layer inside the window
  (moves with the page when it redraws), a small owned / centred window when there is no Doctor window; verb buttons, destructive
  red, the safe choice focused, Esc / Enter, light and dark. Closing while busy now asks right after Closing (not inside it).

## 1.3
- **More from cdb**: `lmvm <blamed module>` (version, build date, company); `!thread` and `.cxr` / `.trap` + `kn` when `!analyze`
  used the bugcheck stack - in plain words on the dump's details and in the report; third-party code there counts as "on the stack".
- **Driver age**: DriverStore package date / version (else the file's) for third-party drivers seen in crashes; older than 3 years
  flagged. Anti-cheat named as anti-cheat, information only (never removed, disabled or touched).
- **WHEA details**: the error record decoded (processor core / memory module + bank / PCIe device; corrected vs fatal).
- **SATA SMART** (reallocated / pending / uncorrectable sectors): opt-in admin read, the helper's second task.
- **Kernel / full memory dumps** (`C:\Windows\MEMORY.DMP`): offered only when there are no minidumps, with size and a warning;
  copied only on click (the helper's third task).

## 1.2.2
- Update prompts show the full version number.

## 1.2.1
- Cleaner wording: Hallow's own names on everyday screens; what powers it is under Settings > About.

## 1.2
- **Watch mode** (optional, off by default): a background helper started at sign-in notices a new 1001 / 41 / 6008 event
  (EventLogWatcher + a catch-up read) and shows one quiet notification after sign-in - never during a full-screen game - that
  opens Doctor on the new crash with "Copy and analyse the new dump".
- **The new crash, compared** with the earlier ones: same bugcheck? same third-party driver on the stack? drivers loaded for the
  first time, kernel drivers installed since the previous crash, changes you marked; one sentence added to the top verdict.
- **Before / after**: mark a change ("removed the emulator", "EXPO off") on the timeline; crash-free days (or crashes) since each.
- Crash-free streak tile (days since the last crash, longest gap); account SIDs scrubbed from reports.

## 1.1
- A cleaner, calmer look matching Hallow Hub: text tabs, borderless cards, quiet buttons, a slim status bar.

## 1.0
- Crash timeline from the event log (1001 / 41 / 6008), codes in plain words, hard shutdowns ("power loss or hard freeze").
- Copy minidumps with one UAC prompt (hash-checked helper, one task); cdb `!analyze -v` + `lm n` per dump, cached.
- Windows-vs-third-party module classification (inbox list + file company / signer) with driver kinds and risk weights.
- Pattern finder: in every crash / sometimes / recently unloaded / on the stack / installed before the first crash; honest verdicts.
- Health: RAM speed vs rated (EXPO / XMP), memory test result + scheduling, BIOS age, disks (NVMe health log), WHEA, stability index.
- Next steps checklist (Open in Hallow Uninstall; Driver Verifier as text only); scrubbed Markdown report.
- Family: pipe, status.json (counts only), theme, crash reports, updater, --snap.

## Next
- Watch mode: optionally copy the new dump on its own at sign-in (would need the helper as a scheduled task - kept manual for now).

## Later / ideas
- ~~Hallow Hub card~~ - done (Hub has a Doctor card).
- Read the BIOS vendor's latest version (needs a per-vendor lookup - opt-in, network).
- A guided "Driver Verifier session" that only *explains* each step and reads the resulting dump - still never turning it on itself.

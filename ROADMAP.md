# Hallow Doctor - roadmap

## 1.2.1 (this version)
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

## 1.3 - next
- **More from cdb**: `!thread` / `.cxr` stack of the faulting thread when `!analyze` used the bugcheck stack; `lmvm <module>` for the
  faulting third-party module's timestamp and version.
- **Driver age**: for third-party drivers in every crash, the file date / version from the DriverStore, flagging drivers older than
  the Windows build.
- **WHEA details**: decode the error record (processor core / memory bank / PCIe device) from the event's raw data.
- **SATA SMART** (reallocated / pending sectors) through an opt-in admin read, added to the same helper as an explicit second task.
- **Kernel / full memory dumps** (`C:\Windows\MEMORY.DMP`): offer to copy only when there are no minidumps; warn about size.
- **Reliability Monitor history**: the stability index over time as a small chart next to the crash timeline.
- Report: an optional "include driver list" appendix for forums that ask for it.
- Watch mode: optionally copy the new dump on its own at sign-in (would need the helper as a scheduled task - kept manual for now).

## Later / ideas
- Hallow Hub card: "4 blue screens this month - likely RAM or a driver" with Open Patterns.
- Read the BIOS vendor's latest version (needs a per-vendor lookup - opt-in, network).
- A guided "Driver Verifier session" that only *explains* each step and reads the resulting dump - still never turning it on itself.

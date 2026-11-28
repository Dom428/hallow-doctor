// Hallow Doctor - blue screen (bugcheck) codes in plain words. Built in: the codes people actually see, what each means, and what
// usually causes it. "Kind" feeds the pattern finder: "memory" codes are the ones that come from something overwriting memory
// (a driver bug or unstable RAM), which is what Windows' own code crashing in different places points to.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace HallowDoctor
{
    public class BugcheckInfo
    {
        public uint Code; public string Name, Plain, Causes, Kind;   // Kind: memory | driver | hardware | storage | graphics | power | system | other
        public bool Known = true;
    }

    public static class Bugchecks
    {
        static readonly Dictionary<uint, BugcheckInfo> table = new Dictionary<uint, BugcheckInfo>();
        static void A(uint code, string name, string kind, string plain, string causes) { table[code] = new BugcheckInfo { Code = code, Name = name, Kind = kind, Plain = plain, Causes = causes }; }
        static Bugchecks()
        {
            A(0x0A, "IRQL_NOT_LESS_OR_EQUAL", "memory", "Kernel code touched memory it wasn't allowed to at that moment.", "Usually a driver bug; sometimes unstable RAM or an overclock.");
            A(0x19, "BAD_POOL_HEADER", "memory", "Windows found its kernel memory pool damaged.", "A driver that wrote past its memory, or unstable RAM.");
            A(0x1A, "MEMORY_MANAGEMENT", "memory", "Windows' memory manager found something inconsistent.", "Unstable or failing RAM (also at EXPO/XMP speed), or a driver corrupting memory.");
            A(0x1E, "KMODE_EXCEPTION_NOT_HANDLED", "memory", "Kernel code hit an error nobody caught.", "A driver bug, or memory that was corrupted under it.");
            A(0x24, "NTFS_FILE_SYSTEM", "storage", "The NTFS file system driver hit a problem.", "Disk errors, a failing drive or cable, or file system damage (run chkdsk).");
            A(0x3B, "SYSTEM_SERVICE_EXCEPTION", "memory", "Windows crashed while handling a request from a program.", "A driver bug or corrupted memory; if Windows' own code is named, look at drivers and RAM rather than Windows.");
            A(0x4E, "PFN_LIST_CORRUPT", "memory", "Windows' list of memory pages was damaged.", "Usually RAM, sometimes a driver.");
            A(0x50, "PAGE_FAULT_IN_NONPAGED_AREA", "memory", "Kernel code used a memory address that doesn't exist.", "A driver bug, unstable RAM, or (less often) antivirus / disk problems.");
            A(0x7A, "KERNEL_DATA_INPAGE_ERROR", "storage", "Windows couldn't read part of its memory back from the disk.", "Disk or cable problems, a failing drive, or RAM.");
            A(0x7B, "INACCESSIBLE_BOOT_DEVICE", "storage", "Windows couldn't reach its own drive while starting.", "Storage driver or BIOS storage mode (AHCI / RAID) changes, or a failing drive.");
            A(0x7E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "memory", "A Windows system thread hit an error nobody caught.", "A driver bug, or corrupted memory; the named module is where it fell over, not always the cause.");
            A(0x7F, "UNEXPECTED_KERNEL_MODE_TRAP", "memory", "The processor raised an error the kernel couldn't handle.", "Hardware (RAM, CPU, overclock, overheating) or a driver.");
            A(0x8E, "KERNEL_MODE_EXCEPTION_NOT_HANDLED", "memory", "Kernel code hit an error nobody caught.", "A driver bug or unstable RAM.");
            A(0x9F, "DRIVER_POWER_STATE_FAILURE", "power", "A driver didn't finish going to sleep or waking up in time.", "Usually a network (Wi-Fi), USB or graphics driver; update it or its firmware.");
            A(0xA0, "INTERNAL_POWER_ERROR", "power", "Windows' power management hit a fatal error.", "Power or sleep settings, a driver, or firmware (BIOS).");
            A(0xBE, "ATTEMPTED_WRITE_TO_READONLY_MEMORY", "memory", "Kernel code tried to write to memory that's read-only.", "A driver bug, or memory corrupted by another driver or unstable RAM.");
            A(0xC2, "BAD_POOL_CALLER", "memory", "Kernel code asked for memory the wrong way.", "Almost always a driver bug.");
            A(0xC4, "DRIVER_VERIFIER_DETECTED_VIOLATION", "driver", "Driver Verifier caught a driver breaking the rules.", "The driver named in the dump. Turn Driver Verifier off again (verifier /reset) when done.");
            A(0xC5, "DRIVER_CORRUPTED_EXPOOL", "memory", "A driver damaged the kernel's memory pool.", "A driver bug; occasionally RAM.");
            A(0xD1, "DRIVER_IRQL_NOT_LESS_OR_EQUAL", "driver", "A driver touched memory it wasn't allowed to at that moment.", "The driver named in the dump (often network, VPN, or antivirus filters).");
            A(0xE2, "MANUALLY_INITIATED_CRASH", "other", "Someone triggered this crash on purpose (a key combination or a tool).", "Nothing is broken - this is a test crash.");
            A(0xED, "UNMOUNTABLE_BOOT_VOLUME", "storage", "Windows couldn't mount its own drive.", "File system damage, a failing drive, or storage driver problems.");
            A(0xEF, "CRITICAL_PROCESS_DIED", "system", "A process Windows can't live without stopped.", "Damaged system files, disk problems, a driver, or security software.");
            A(0xF4, "CRITICAL_OBJECT_TERMINATION", "storage", "A critical Windows process ended unexpectedly.", "Often the disk (a failing SSD or cable) or damaged system files.");
            A(0xFC, "ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY", "memory", "Kernel code tried to run code from data memory.", "A driver bug, or memory corruption.");
            A(0x101, "CLOCK_WATCHDOG_TIMEOUT", "hardware", "One processor core stopped answering the others.", "CPU or overclock / undervolt instability, BIOS, or overheating.");
            A(0x109, "CRITICAL_STRUCTURE_CORRUPTION", "memory", "Windows found one of its core structures modified.", "A driver patching the kernel (some anti-cheat / old tools), or unstable RAM.");
            A(0x116, "VIDEO_TDR_FAILURE", "graphics", "The graphics driver stopped responding and couldn't be restarted.", "Graphics driver, GPU overclock, overheating, or the graphics card's power.");
            A(0x117, "VIDEO_TDR_TIMEOUT_DETECTED", "graphics", "The graphics driver stopped responding.", "Graphics driver or GPU instability.");
            A(0x119, "VIDEO_SCHEDULER_INTERNAL_ERROR", "graphics", "The graphics scheduler hit a fatal error.", "Graphics driver or GPU.");
            A(0x124, "WHEA_UNCORRECTABLE_ERROR", "hardware", "The hardware itself reported an error it couldn't fix.", "Hardware: CPU, RAM, overclock / undervolt (PBO, Curve Optimizer, EXPO/XMP), overheating, or power.");
            A(0x133, "DPC_WATCHDOG_VIOLATION", "driver", "A driver kept a processor busy for too long.", "Storage (SSD firmware / storage driver), network, or graphics drivers.");
            A(0x139, "KERNEL_SECURITY_CHECK_FAILURE", "memory", "Windows caught one of its data structures damaged.", "A driver bug or memory corruption (unstable RAM).");
            A(0x13A, "KERNEL_MODE_HEAP_CORRUPTION", "memory", "The kernel's memory heap was damaged.", "A driver bug or unstable RAM.");
            A(0x154, "UNEXPECTED_STORE_EXCEPTION", "storage", "The memory compression store hit an error.", "Disk / SSD problems, or RAM.");        }

        // 0x1000007E and friends are the same code with a "parameters are 64-bit" flag
        public static uint Normalize(uint code) { return (code & 0xF0000000) == 0x10000000 ? code & 0x0FFFFFFF : code; }

        public static BugcheckInfo Get(uint code)
        {
            code = Normalize(code); BugcheckInfo b;
            if (table.TryGetValue(code, out b)) return b;
            return new BugcheckInfo { Code = code, Name = "Stop code " + Hex(code), Kind = "other", Known = false, Plain = "A blue screen code Hallow Doctor doesn't have plain words for.", Causes = "Search Microsoft's bug check code reference for " + Hex(code) + "." };
        }
        public static IEnumerable<BugcheckInfo> All { get { return table.Values; } }
        public static bool IsMemoryKind(uint code) { return Get(code).Kind == "memory"; }

        // "0x3B" (no padding, upper case)
        public static string Hex(uint code) { return "0x" + Normalize(code).ToString("X", CultureInfo.InvariantCulture); }

        // "0x0000003b", "3b" (hex) -> code
        public static bool TryParseHex(string s, out uint code)
        {
            code = 0; if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim(); if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            ulong v; if (!ulong.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            code = (uint)(v & 0xFFFFFFFF); return true;
        }
        // event 41's BugcheckCode is decimal ("59" = 0x3B); some tools write hex with 0x
        public static bool TryParseAny(string s, out uint code)
        {
            code = 0; if (string.IsNullOrWhiteSpace(s)) return false; s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return TryParseHex(s, out code);
            ulong v; if (!ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return false;
            code = (uint)(v & 0xFFFFFFFF); return true;
        }
    }
}

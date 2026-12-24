using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Highlr;

/// <summary>Ties a program to this app: when the app goes, however it goes, Windows ends it. No OBS streams on with nobody to stop it.</summary>
internal sealed partial class Together
{
    private const int ExtendedLimits = 9;
    private const uint KillOnClose = 0x2000;

    private readonly nint job = CreateJobObjectW(0, 0);

    /// <summary>Makes the tie, for whatever is added.</summary>
    public Together()
    {
        var limits = new Limits { Flags = KillOnClose };
        SetInformationJobObject(job, ExtendedLimits, ref limits, Marshal.SizeOf<Limits>());
    }

    /// <summary>Ties a program just started.</summary>
    public void Add(Process process) => AssignProcessToJobObject(job, process.Handle);

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION: only its flags are set
    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint SmallestSet, BiggestSet;
        public uint Processes;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint CreateJobObjectW(nint security, nint name);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(nint job, int kind, ref Limits limits, int size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);
}

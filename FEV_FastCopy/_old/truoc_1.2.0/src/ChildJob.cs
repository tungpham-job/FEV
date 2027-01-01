using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FevFastCopy
{
    // このプロセスが終了すると子プロセス (robocopy) も終了するジョブオブジェクト
    internal static class ChildJob
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Basic
        {
            public long PerProcessTime, PerJobTime;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSet, MaximumWorkingSet;
            public uint ActiveProcesses;
            public UIntPtr Affinity;
            public uint Priority, Scheduling;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Extended
        {
            public Basic BasicLimit;
            public ulong Read, Write, Other, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr job, int kind, ref Extended info, int size);
        [DllImport("kernel32.dll")]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        private const uint KillOnClose = 0x2000;
        private const int ExtendedLimit = 9;
        private static readonly IntPtr handle = Create();

        private static IntPtr Create()
        {
            IntPtr job = CreateJobObject(IntPtr.Zero, null);
            Extended info = new Extended();
            info.BasicLimit.LimitFlags = KillOnClose;
            SetInformationJobObject(job, ExtendedLimit, ref info, Marshal.SizeOf(typeof(Extended)));
            return job;
        }

        public static void Add(Process process)
        {
            try { AssignProcessToJobObject(handle, process.Handle); }
            catch (InvalidOperationException) { }   // すでに終了
        }
    }
}
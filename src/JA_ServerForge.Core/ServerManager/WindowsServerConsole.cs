using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace JA_ServerForge.ServerManager;

/// <summary>Access only a console belonging to our running child. Never send input
/// to the active desktop window, an inherited terminal or another server.</summary>
internal static class WindowsServerConsole
{
    // AttachConsole changes process-wide state. Never detach a pre-existing console.
    private static readonly object Gate = new();

    private static T Attached<T>(Process child, Func<T> action, T fallback)
    {
        lock (Gate)
        {
            if (child.HasExited || !AttachConsole(child.Id)) return fallback;
            try
            {
                var ids = new int[2];
                if (GetConsoleProcessList(ids, 2) != 2 || !ids.Contains(child.Id) ||
                    !ids.Contains(Environment.ProcessId) || child.HasExited) return fallback;
                return action();
            }
            finally { FreeConsole(); }
        }
    }

    // OpenJK reads KEY_EVENT records, not a byte stream. One batch per command.
    public static bool Send(Process child, string command)
    {
        if (command.Length is 0 or > 254 || command.Any(c => c < ' ' || c > '~')) return false;
        return Attached(child, () =>
        {
            using var input = CreateFileW("CONIN$", 0xC0000000, 3, 0, 3, 0, 0);
            if (input.IsInvalid) return false;
            var events = (command + "\r").Select(c => new InputRecord
            {
                Type = 1, Down = 1, Count = 1, Key = (ushort)(c == '\r' ? 13 : 0), Character = c
            }).ToArray();
            return WriteConsoleInputW(input, events, events.Length, out int sent) && sent == events.Length;
        }, false);
    }

    [StructLayout(LayoutKind.Explicit, Size = 20)]
    private struct InputRecord
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(4)] public int Down;
        [FieldOffset(8)] public ushort Count;
        [FieldOffset(10)] public ushort Key;
        [FieldOffset(14)] public ushort Character;
    }

    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();
    [DllImport("kernel32.dll")] private static extern int GetConsoleProcessList([Out] int[] ids, int count);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, int share, nint security, int mode, int attributes, nint template);
    [DllImport("kernel32.dll")] private static extern bool WriteConsoleInputW(SafeFileHandle input, InputRecord[] records, int size, out int written);
}

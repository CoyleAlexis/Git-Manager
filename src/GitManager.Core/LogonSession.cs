using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GitManager.Core;

/// <summary>
/// Tells us when the current Windows sign-in session started.
///
/// Why not use the boot time? Because of Windows Fast Startup: "Shut down" doesn't really
/// restart the kernel, so Windows keeps reporting the same boot time (on this laptop it says
/// November 21, weeks ago). But Fast Startup DOES sign you out, so after any shutdown or restart
/// you get a brand new sign-in session. Sleep and hibernate keep the session. That matches what
/// "until I restart my laptop" means for us.
/// </summary>
public static class LogonSession
{
    /// <summary>When the current sign-in session started, or null if Windows wouldn't tell us.</summary>
    public static DateTime? GetStartTimeUtc()
    {
        try
        {
            int sessionId = Process.GetCurrentProcess().SessionId;
            if (!WTSQuerySessionInformationW(IntPtr.Zero, sessionId, WTSSessionInfo, out IntPtr buffer, out _))
                return null;
            try
            {
                var info = Marshal.PtrToStructure<WtsInfo>(buffer);
                return info.LogonTime == 0 ? null : DateTime.FromFileTimeUtc(info.LogonTime);
            }
            finally
            {
                WTSFreeMemory(buffer);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ArgumentException)
        {
            return null;
        }
    }

    private const int WTSSessionInfo = 24; // "give me the WTSINFOW structure"

    // The layout must match Windows' WTSINFOW structure exactly. Times are Windows FILETIME numbers.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WtsInfo
    {
        public int State;
        public int SessionId;
        public int IncomingBytes;
        public int OutgoingBytes;
        public int IncomingFrames;
        public int OutgoingFrames;
        public int IncomingCompressedBytes;
        public int OutgoingCompressedBytes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string WinStationName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)] public string Domain;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string UserName;
        public long ConnectTime;
        public long DisconnectTime;
        public long LastInputTime;
        public long LogonTime;
        public long CurrentTime;
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQuerySessionInformationW(
        IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytesReturned);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);
}

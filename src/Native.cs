using System;
using System.Runtime.InteropServices;

namespace UsbSicherung
{
    /// <summary>Windows-Funktionen, die .NET nicht direkt anbietet.</summary>
    internal static class Native
    {
        public const int WM_QUERYENDSESSION = 0x0011;
        public const int WM_ENDSESSION = 0x0016;
        public const int WM_DEVICECHANGE = 0x0219;
        public const int DBT_DEVICEARRIVAL = 0x8000;
        public const long ENDSESSION_LOGOFF = 0x80000000L;
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xffff);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool ShutdownBlockReasonCreate(IntPtr hWnd, string reason);

        [DllImport("user32.dll")]
        public static extern bool ShutdownBlockReasonDestroy(IntPtr hWnd);

        [DllImport("kernel32.dll")]
        public static extern bool SetProcessShutdownParameters(uint dwLevel, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string message);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        // Kopieren mit Fortschrittsmeldung
        public const uint PROGRESS_CONTINUE = 0;
        public const uint PROGRESS_CANCEL = 1;
        public const int ERROR_REQUEST_ABORTED = 1235;

        public delegate uint CopyProgressRoutine(long totalFileSize, long totalBytesTransferred,
            long streamSize, long streamBytesTransferred, uint streamNumber, uint callbackReason,
            IntPtr sourceFile, IntPtr destinationFile, IntPtr data);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CopyFileEx(string existingFileName, string newFileName,
            CopyProgressRoutine progressRoutine, IntPtr data, ref int cancel, uint copyFlags);
    }
}

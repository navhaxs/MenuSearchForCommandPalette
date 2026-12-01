using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace MenuSearch.Core;

public static unsafe class AppIcon
{
    /// <summary>Full path of the executable that owns <paramref name="hwnd"/>, or null if it cannot be determined.</summary>
    public static string? GetExecutablePath(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        uint processId;
        if (PInvoke.GetWindowThreadProcessId(new HWND(hwnd), &processId) == 0 || processId == 0)
        {
            return null;
        }

        var process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process.IsNull)
        {
            return null;
        }

        try
        {
            const int Capacity = 1024;
            var buffer = stackalloc char[Capacity];
            var length = (uint)Capacity;
            return PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, &length)
                ? new string(buffer, 0, (int)length)
                : null;
        }
        finally
        {
            PInvoke.CloseHandle(process);
        }
    }
}

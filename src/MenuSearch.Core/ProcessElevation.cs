using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;

namespace MenuSearch.Core;

public static unsafe class ProcessElevation
{
    public static bool CurrentProcessIsElevated() => IsElevated((uint)Environment.ProcessId);

    /// <summary>True when the process runs elevated. A process that cannot be queried counts as elevated.</summary>
    public static bool IsElevated(uint processId)
    {
        var process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process.IsNull)
        {
            return true;
        }

        try
        {
            HANDLE token;
            if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, &token))
            {
                return true;
            }

            try
            {
                TOKEN_ELEVATION elevation;
                uint returned;
                if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), &returned))
                {
                    return true;
                }

                return elevation.TokenIsElevated != 0;
            }
            finally
            {
                PInvoke.CloseHandle(token);
            }
        }
        finally
        {
            PInvoke.CloseHandle(process);
        }
    }
}

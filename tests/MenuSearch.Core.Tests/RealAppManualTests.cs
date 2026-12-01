using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace MenuSearch.Core.Tests;

public class RealAppManualTests(ITestOutputHelper output)
{
    [Fact(Skip = "manual: launches msinfo32 and prints what each provider reads; run by removing Skip")]
    public void Msinfo32_menus()
    {
        using var process = Process.Start(new ProcessStartInfo("msinfo32.exe") { UseShellExecute = true })!;
        try
        {
            IntPtr hwnd = IntPtr.Zero;
            for (var i = 0; i < 100 && hwnd == IntPtr.Zero; i++)
            {
                Thread.Sleep(100);
                process.Refresh();
                hwnd = process.MainWindowHandle;
            }

            output.WriteLine($"REAL hwnd={hwnd} pid={process.Id} elevated={ProcessElevation.IsElevated((uint)process.Id)}");
            var sw = Stopwatch.StartNew();
            var win32 = new Win32MenuProvider().GetCommands(hwnd, CancellationToken.None);
            output.WriteLine($"REAL win32 count={win32.Count} in {sw.ElapsedMilliseconds}ms; first: {string.Join(" | ", win32.Take(6).Select(c => c.DisplayPath + (c.Shortcut is null ? "" : $" [{c.Shortcut}]")))}");
            sw.Restart();
            var uia = new UiaMenuProvider().GetCommands(hwnd, CancellationToken.None);
            output.WriteLine($"REAL uia count={uia.Count} in {sw.ElapsedMilliseconds}ms; first: {string.Join(" | ", uia.Take(6).Select(c => c.DisplayPath))}");
            var scan = MenuScanner.Scan(hwnd, new CompositeMenuProvider(new Win32MenuProvider(), new UiaMenuProvider()), CancellationToken.None);
            output.WriteLine($"REAL composite status={scan.Status} count={scan.Commands.Count}");
        }
        finally
        {
            process.CloseMainWindow();
            if (!process.WaitForExit(3000))
            {
                process.Kill();
            }
        }
    }
}

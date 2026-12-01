using System.Runtime.InteropServices;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace MenuSearch.Core.Tests;

public class ResolveManualTests(ITestOutputHelper output)
{
    [Fact(Skip = "manual: prints the window Resolve() picks")]
    public void Prints_the_window_Resolve_picks()
    {
        var hwnd = TargetWindowResolver.Resolve();
        var title = new StringBuilder(256);
        _ = GetWindowText(hwnd, title, 256);
        output.WriteLine($"RESOLVED hwnd={hwnd} title='{title}'");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1838", Justification = "manual helper")]
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
}

using System;
using System.IO;

namespace MenuSearch;

/// <summary>
/// Opt-in diagnostics for learning how Command Palette drives the page. Active only when the file
/// %LOCALAPPDATA%\MenuSearch\trace.enabled exists; writes %LOCALAPPDATA%\MenuSearch\trace.log.
/// </summary>
internal static class Trace
{
    private static readonly string Directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MenuSearch");

    public static void Log(string message)
    {
        try
        {
            if (File.Exists(Path.Combine(Directory, "trace.enabled")))
            {
                File.AppendAllText(Path.Combine(Directory, "trace.log"), $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
            // diagnostics must never break the extension
        }
    }
}

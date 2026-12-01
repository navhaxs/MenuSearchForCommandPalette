using System.Security.Cryptography;
using System.Text;

namespace MenuSearch.Core;

/// <summary>
/// Keeps an app's icon as a PNG file so every result row can point at the same file. Sharing one in-memory
/// stream between rows left some rows blank in Command Palette.
/// </summary>
public static class AppIconCache
{
    /// <summary>
    /// Path of the cached icon for <paramref name="exePath"/>, rendering it with <paramref name="render"/> only when
    /// there is no cached file yet. Null when the icon cannot be rendered. A changed executable gets a fresh icon.
    /// </summary>
    public static string? GetOrCreateFile(string exePath, string cacheDirectory, Func<byte[]?> render)
    {
        var stamp = File.Exists(exePath) ? File.GetLastWriteTimeUtc(exePath).Ticks : 0;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{exePath.ToUpperInvariant()}|{stamp}")))[..32];
        var file = Path.Combine(cacheDirectory, key + ".png");
        if (File.Exists(file))
        {
            return file;
        }

        var bytes = render();
        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }

        Directory.CreateDirectory(cacheDirectory);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, file, overwrite: true);
        return file;
    }
}

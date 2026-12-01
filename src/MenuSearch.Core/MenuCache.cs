using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MenuSearch.Core;

/// <summary>One remembered menu command: where it is in the menus and its shortcut hint.</summary>
public sealed record CachedCommand(string[] Path, string? Shortcut);

/// <summary>
/// Remembers an app's menus between sessions, one file per app. Entries are tied to the executable's last-write
/// time, so an updated app is scanned again. Used for apps whose menus can only be read by opening them.
/// </summary>
public sealed class MenuCache(string directory)
{
    private sealed record Entry(string Exe, long Stamp, DateTime SavedUtc, CachedCommand[] Commands);

    /// <summary>The remembered commands (possibly none), or null when the app was never saved or its executable changed.</summary>
    public IReadOnlyList<CachedCommand>? Load(string exePath)
    {
        try
        {
            var file = FileFor(exePath);
            if (!File.Exists(file))
            {
                return null;
            }

            var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(file));
            return entry is not null && entry.Stamp == StampOf(exePath) && entry.Commands is not null ? entry.Commands : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(string exePath, IReadOnlyList<CachedCommand> commands)
    {
        Directory.CreateDirectory(directory);
        var file = FileFor(exePath);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new Entry(exePath, StampOf(exePath), DateTime.UtcNow, [.. commands])));
        File.Move(temp, file, overwrite: true);
    }

    private static long StampOf(string exePath) => File.Exists(exePath) ? File.GetLastWriteTimeUtc(exePath).Ticks : 0;

    private string FileFor(string exePath)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(exePath.ToUpperInvariant())))[..32];
        return Path.Combine(directory, key + ".json");
    }
}

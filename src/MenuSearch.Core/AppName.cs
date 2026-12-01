using System.Diagnostics;

namespace MenuSearch.Core;

public static class AppName
{
    /// <summary>A friendly name for the app that owns <paramref name="exePath"/> (file description, product name, or file name).</summary>
    public static string FromExecutable(string exePath)
    {
        string? description = null;
        string? product = null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            description = info.FileDescription;
            product = info.ProductName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // no readable version info: fall back to the file name
        }

        return Choose(description, product, exePath);
    }

    public static string Choose(string? fileDescription, string? productName, string exePath)
    {
        if (!string.IsNullOrWhiteSpace(fileDescription))
        {
            return fileDescription.Trim();
        }

        if (!string.IsNullOrWhiteSpace(productName))
        {
            return productName.Trim();
        }

        return Path.GetFileNameWithoutExtension(exePath);
    }
}

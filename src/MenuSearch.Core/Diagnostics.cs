namespace MenuSearch.Core;

/// <summary>Optional diagnostics sink. The extension points it at its opt-in trace log; it is null (silent) by default.</summary>
public static class Diagnostics
{
    public static Action<string>? Sink { get; set; }

    public static bool Enabled => Sink is not null;

    internal static void Log(string message) => Sink?.Invoke(message);
}

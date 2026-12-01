// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MenuSearch.Core;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace MenuSearch;

// The page (and its CancellationTokenSource) lives for the whole extension process, so there is nothing to dispose.
#pragma warning disable CA1001
internal sealed partial class MenuSearchPage : DynamicListPage
{
    // Building thousands of ListItems over COM is slow; show the best matches only.
    private const int MaxResults = 500;

    private const string DefaultPlaceholder = "Search menu items in the active app";

    private static readonly string LocalData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MenuSearch");

    private static readonly string IconCacheDirectory = Path.Combine(LocalData, "icons");

    // Classic Win32 menus are read silently on every opening. Anything else would have to be opened on screen (UI
    // Automation), which the user must ask for; the result is kept in this cache.
    private readonly IMenuProvider _win32 = new Win32MenuProvider();
    private readonly MenuCache _menuCache = new(Path.Combine(LocalData, "menus"));

    // Command Palette gives no "page opened" signal, so rescans follow the window behind the palette and the age of
    // the last scan (see RescanPolicy).
    private readonly RescanPolicy _policy = new(() => Environment.TickCount64, TimeSpan.FromSeconds(5));
    private readonly object _gate = new();

    private CancellationTokenSource? _scanCancel;
    private Timer? _sessionWatch;
    private ScanResult? _scan; // null while a scan is running
    private IntPtr _target;
    private string? _exe;
    private string? _appName;
    private IconInfo? _appIcon;

    public MenuSearchPage()
    {
        Icon = IconHelpers.FromRelativePath("Assets\\MenuSearch.png");
        Title = "Search Menu Items";
        Name = "Open";
        PlaceholderText = DefaultPlaceholder;
    }

    public override IListItem[] GetItems()
    {
        var visible = FocusGuard.IsPaletteVisible() || FocusGuard.CapturePaletteWindow() != IntPtr.Zero;
        var rescan = _policy.ShouldRescan(TargetWindowResolver.Resolve, visible, out var target);
        Trace.Log($"GetItems visible={visible} rescan={rescan} target={target} query='{SearchText}'");
        if (visible)
        {
            WatchSession();
        }

        if (rescan)
        {
            StartScan(target);
        }

        return BuildItems();
    }

    public override void UpdateSearchText(string oldSearch, string newSearch)
    {
        Trace.Log($"UpdateSearchText '{oldSearch}' -> '{newSearch}'");
        RaiseItemsChanged();
    }

    /// <summary>Polls until the palette is hidden, then ends the session so the next opening starts a new one.</summary>
    private void WatchSession()
    {
        lock (_gate)
        {
            _sessionWatch ??= new Timer(_ =>
            {
                if (FocusGuard.IsPaletteVisible())
                {
                    return;
                }

                // Ignored while a scan runs; the timer keeps polling until it takes effect.
                if (!_policy.EndSession())
                {
                    return;
                }

                Trace.Log("session ended (palette hidden)");
                lock (_gate)
                {
                    _sessionWatch?.Dispose();
                    _sessionWatch = null;
                }
            }, null, 400, 300);
        }
    }

    private sealed record ScanOutcome(IntPtr Target, ScanResult Result, string? Exe, string? AppName, IconInfo? Icon);

    // Classic menus and saved scans take milliseconds. Use their result right inside GetItems: a change notification
    // raised this early can fire before the host is listening for it, which left the list stuck on "Reading...".
    private static readonly TimeSpan QuickScanWait = TimeSpan.FromMilliseconds(1500);

    private void StartScan(IntPtr target)
    {
        CancellationTokenSource cancel;
        lock (_gate)
        {
            _scanCancel?.Cancel();
            cancel = _scanCancel = new CancellationTokenSource();
            _scan = null;
        }

        _policy.NoteScanStarted(target);
        IsLoading = true;
        Trace.Log($"scan start target={target}");

        var finished = SyncOrAsync.TryRun(
            () => ReadMenus(target, cancel.Token),
            QuickScanWait,
            late =>
            {
                if (late is not null && Apply(late, cancel))
                {
                    IsLoading = false;
                    RaiseItemsChanged();
                }
            },
            out var outcome);

        if (finished && outcome is not null && Apply(outcome, cancel))
        {
            IsLoading = false;
        }
    }

    private ScanOutcome? ReadMenus(IntPtr target, CancellationToken ct)
    {
        var exe = AppIcon.GetExecutablePath(target);
        ScanResult result;
        try
        {
            result = MenuScanner.ScanQuick(target, _win32, _menuCache, _ => exe, ct);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Trace.Log($"scan failed: {ex}");
            result = new ScanResult(ScanStatus.NoMenus, []);
        }

        return new ScanOutcome(target, result, exe, exe is null ? null : AppName.FromExecutable(exe), LoadAppIcon(exe));
    }

    /// <summary>Publishes a finished scan unless a newer one replaced it. Returns whether it was applied.</summary>
    private bool Apply(ScanOutcome outcome, CancellationTokenSource cancel)
    {
        lock (_gate)
        {
            if (cancel.IsCancellationRequested)
            {
                return false;
            }

            _target = outcome.Target;
            _scan = outcome.Result;
            _exe = outcome.Exe;
            _appName = outcome.AppName;
            _appIcon = outcome.Icon;
        }

        PlaceholderText = outcome.AppName is null ? DefaultPlaceholder : $"Search {outcome.AppName} menus";
        _policy.NoteScanCompleted();
        Trace.Log($"scan done status={outcome.Result.Status} source={outcome.Result.Source} commands={outcome.Result.Commands.Count}");
        return true;
    }

    private IListItem[] BuildItems()
    {
        ScanResult? scan;
        IntPtr target;
        string? exe;
        string? appName;
        IconInfo? appIcon;
        lock (_gate)
        {
            scan = _scan;
            target = _target;
            exe = _exe;
            appName = _appName;
            appIcon = _appIcon;
        }

        if (scan is null)
        {
            return [new ListItem(new NoOpCommand()) { Title = "Reading this app's menus..." }];
        }

        var items = new List<IListItem>();
        var name = appName ?? "this app";

        if (scan.Status == ScanStatus.NeedsScan && exe is not null)
        {
            items.Add(ScanRow(
                target,
                exe,
                name,
                appIcon,
                $"Scan {name} menus",
                "Its menus can only be read by opening them. The palette closes while they flash open once; the result is saved."));
            return [.. items];
        }

        if (scan.Status == ScanStatus.Ok)
        {
            items.AddRange(MenuFilter.Apply(scan.Commands, SearchText, MaxResults).Select(command => CommandRow(target, command, appIcon)));
        }
        else
        {
            items.Add(new ListItem(new NoOpCommand()) { Title = StatusMessage(scan.Status, name) });
        }

        // Saved (opened-on-screen) menus can go out of date, so offer a deliberate rescan at the end of the list.
        if (scan.Source == ScanSource.Cache && exe is not null && string.IsNullOrWhiteSpace(SearchText))
        {
            items.Add(ScanRow(
                target,
                exe,
                name,
                appIcon,
                $"Refresh {name} menus",
                "Scan again if its menus changed. The palette closes while they flash open once."));
        }

        return [.. items];
    }

    private ListItem ScanRow(IntPtr target, string exe, string appName, IconInfo? appIcon, string title, string subtitle)
    {
        var row = new ListItem(new ScanMenusCommand(target, exe, appName, _menuCache, _policy.Invalidate))
        {
            Title = title,
            Subtitle = subtitle,
        };
        if (appIcon is not null)
        {
            row.Icon = appIcon;
        }

        return row;
    }

    private static ListItem CommandRow(IntPtr target, MenuCommand command, IconInfo? appIcon)
    {
        var item = new ListItem(new InvokeMenuCommand(target, command))
        {
            Title = command.Path[^1],
            Subtitle = command.DisplayPath,
            Tags = command.Shortcut is { } shortcut ? [new Tag(shortcut)] : [],
        };
        if (appIcon is not null)
        {
            item.Icon = appIcon;
        }

        return item;
    }

    /// <summary>
    /// The target app's icon, as a file shared by every result row (one shared in-memory stream left some rows blank).
    /// Null when unavailable.
    /// </summary>
    private static IconInfo? LoadAppIcon(string? exe)
    {
        if (exe is null)
        {
            return null;
        }

        try
        {
            var file = AppIconCache.GetOrCreateFile(exe, IconCacheDirectory, () => RenderIcon(exe));
            return file is null ? null : new IconInfo(file);
        }
        catch (Exception ex)
        {
            Trace.Log($"app icon failed: {ex.Message}");
            return null;
        }
    }

    private static byte[]? RenderIcon(string exe)
    {
        var stream = ThumbnailHelper.GetThumbnail(exe).GetAwaiter().GetResult();
        if (stream is null)
        {
            return null;
        }

        stream.Seek(0);
        using var memory = new MemoryStream();
        stream.AsStreamForRead().CopyTo(memory);
        return memory.ToArray();
    }

    private static string StatusMessage(ScanStatus status, string appName) => status switch
    {
        ScanStatus.NoWindow => "No app window found",
        ScanStatus.Elevated => "Target app is running as administrator",
        _ => $"{appName} doesn't expose menus",
    };
}

// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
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

    private readonly IMenuProvider _provider = new CompositeMenuProvider(new Win32MenuProvider(), new UiaMenuProvider());

    // Command Palette gives no "page opened" signal, so rescans follow the window behind the palette, the age of the
    // last scan, and whether the user is typing (see RescanPolicy).
    private readonly RescanPolicy _policy = new(() => Environment.TickCount64, TimeSpan.FromSeconds(5));
    private readonly object _gate = new();

    private CancellationTokenSource? _scanCancel;
    private Timer? _sessionWatch;
    private ScanResult? _scan; // null while a scan is running
    private IntPtr _target;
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

                // Ignored while our own scan runs (it makes the palette hide); the timer keeps polling until it takes effect.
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

        // Reading some apps' menus (UI Automation opening real popups) activates them and takes keyboard focus away
        // from the palette. Remember the palette now and give focus back when the scan ends.
        var palette = FocusGuard.CapturePaletteWindow();
        Trace.Log($"scan start target={target} palette={palette}");
        _ = Task.Run(() =>
        {
            ScanResult result;
            try
            {
                result = MenuScanner.Scan(target, _provider, cancel.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Trace.Log($"scan failed: {ex}");
                result = new ScanResult(ScanStatus.NoMenus, []);
            }
            finally
            {
                var restored = FocusGuard.Restore(palette);
                Trace.Log($"palette={palette} foreground-restored={restored}");
            }

            var exe = AppIcon.GetExecutablePath(target);
            var appIcon = LoadAppIcon(exe);
            var appName = exe is null ? null : AppName.FromExecutable(exe);
            lock (_gate)
            {
                if (cancel.IsCancellationRequested)
                {
                    return;
                }

                _target = target;
                _scan = result;
                _appIcon = appIcon;
            }

            PlaceholderText = appName is null ? DefaultPlaceholder : $"Search {appName} menus";
            _policy.NoteScanCompleted();
            Trace.Log($"scan done status={result.Status} commands={result.Commands.Count}");
            IsLoading = false;
            RaiseItemsChanged();
        });
    }

    private IListItem[] BuildItems()
    {
        ScanResult? scan;
        IntPtr target;
        IconInfo? appIcon;
        lock (_gate)
        {
            scan = _scan;
            target = _target;
            appIcon = _appIcon;
        }

        if (scan is null)
        {
            return [new ListItem(new NoOpCommand()) { Title = "Reading this app's menus..." }];
        }

        if (scan.Status != ScanStatus.Ok)
        {
            return [new ListItem(new NoOpCommand()) { Title = StatusMessage(scan.Status) }];
        }

        return MenuFilter.Apply(scan.Commands, SearchText, MaxResults)
            .Select(command =>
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

                return (IListItem)item;
            })
            .ToArray();
    }

    private static readonly string IconCacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MenuSearch",
        "icons");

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

    private static string StatusMessage(ScanStatus status) => status switch
    {
        ScanStatus.NoWindow => "No app window found",
        ScanStatus.Elevated => "Target app is running as administrator",
        _ => "This app doesn't expose menus",
    };
}

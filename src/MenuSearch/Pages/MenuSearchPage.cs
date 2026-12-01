// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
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
    // The page object lives as long as the extension, and Command Palette gives no "page opened" signal we know of.
    // GetItems() arriving after this much silence means the palette was (re)opened: scan the app behind it again.
    private static readonly long IdleRescanTicks = Stopwatch.Frequency * 3 / 2;

    // Building thousands of ListItems over COM is slow; show the best matches only.
    private const int MaxResults = 500;

    private readonly IMenuProvider _provider = new CompositeMenuProvider(new Win32MenuProvider(), new UiaMenuProvider());
    private readonly object _gate = new();

    private CancellationTokenSource? _scanCancel;
    private ScanResult? _scan; // null while a scan is running
    private IntPtr _target;
    private string _query = string.Empty;
    private long _lastActivity;

    public MenuSearchPage()
    {
        Icon = IconHelpers.FromRelativePath("Assets\\StoreLogo.png");
        Title = "Search Menu Items";
        Name = "Open";
        PlaceholderText = "Search the menus of the app behind this window";
    }

    public override IListItem[] GetItems()
    {
        var reopened = Touch();
        Trace.Log($"GetItems reopened={reopened} query='{_query}'");
        if (reopened || _scanCancel is null)
        {
            StartScan();
        }

        return BuildItems();
    }

    public override void UpdateSearchText(string oldSearch, string newSearch)
    {
        Trace.Log($"UpdateSearchText '{oldSearch}' -> '{newSearch}'");
        _query = newSearch;
        Touch();
        RaiseItemsChanged();
    }

    /// <summary>Marks activity and reports whether the page had been idle long enough to count as a fresh open.</summary>
    private bool Touch()
    {
        var now = Stopwatch.GetTimestamp();
        return now - Interlocked.Exchange(ref _lastActivity, now) > IdleRescanTicks;
    }

    private void StartScan()
    {
        CancellationTokenSource cancel;
        lock (_gate)
        {
            _scanCancel?.Cancel();
            cancel = _scanCancel = new CancellationTokenSource();
            _scan = null;
        }

        IsLoading = true;
        _ = Task.Run(() =>
        {
            ScanResult result;
            var target = IntPtr.Zero;
            try
            {
                target = TargetWindowResolver.Resolve();
                Trace.Log($"scan target={target}");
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

            lock (_gate)
            {
                if (cancel.IsCancellationRequested)
                {
                    return;
                }

                _target = target;
                _scan = result;
            }

            Trace.Log($"scan done status={result.Status} commands={result.Commands.Count}");
            IsLoading = false;
            RaiseItemsChanged();
        });
    }

    private IListItem[] BuildItems()
    {
        ScanResult? scan;
        IntPtr target;
        lock (_gate)
        {
            scan = _scan;
            target = _target;
        }

        if (scan is null)
        {
            return [];
        }

        if (scan.Status != ScanStatus.Ok)
        {
            return [new ListItem(new NoOpCommand()) { Title = StatusMessage(scan.Status) }];
        }

        return MenuFilter.Apply(scan.Commands, _query, MaxResults)
            .Select(command => (IListItem)new ListItem(new InvokeMenuCommand(target, command))
            {
                Title = command.Path[^1],
                Subtitle = command.DisplayPath,
                Tags = command.Shortcut is { } shortcut ? [new Tag(shortcut)] : [],
            })
            .ToArray();
    }

    private static string StatusMessage(ScanStatus status) => status switch
    {
        ScanStatus.NoWindow => "No app window found",
        ScanStatus.Elevated => "Target app is running as administrator",
        _ => "This app doesn't expose menus",
    };
}

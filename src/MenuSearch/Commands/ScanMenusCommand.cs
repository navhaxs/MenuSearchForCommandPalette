// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Threading;
using System.Threading.Tasks;
using MenuSearch.Core;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace MenuSearch;

/// <summary>
/// Reads an app's menus with UI Automation, which opens each menu briefly (apps like Qt ones show real popups, take
/// focus, and make the palette hide), and saves them. Only ever run because the user chose to.
/// </summary>
internal sealed partial class ScanMenusCommand : InvokableCommand
{
    // The user asked for this scan, so allow big menus (hundreds of items) to finish.
    private static readonly TimeSpan ScanBudget = TimeSpan.FromSeconds(30);

    private readonly IntPtr _window;
    private readonly string _exe;
    private readonly string _appName;
    private readonly MenuCache _cache;
    private readonly Action _onSaved;

    public ScanMenusCommand(IntPtr window, string exe, string appName, MenuCache cache, Action onSaved)
    {
        _window = window;
        _exe = exe;
        _appName = appName;
        _cache = cache;
        _onSaved = onSaved;
        Name = "Scan menus";
    }

    public override ICommandResult Invoke()
    {
        Trace.Log($"Scan menus start app='{_appName}' window={_window}");
        int count;
        try
        {
            count = Task.Run(() => UiaScanService.ScanAndCache(_window, _exe, new UiaMenuProvider(ScanBudget), _cache, CancellationToken.None))
                .GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Trace.Log($"Scan menus failed: {ex}");
            return CommandResult.ShowToast($"Couldn't read {_appName}'s menus");
        }

        Trace.Log($"Scan menus saved commands={count}");
        _onSaved();

        // The scan makes the palette hide and can leave another window in front: put the app back in front.
        var window = _window;
        _ = Task.Delay(150).ContinueWith(_ => Trace.Log($"focus returned to app={FocusGuard.RestoreToApp(window)}"), TaskScheduler.Default);

        return CommandResult.ShowToast(count == 0
            ? $"{_appName} exposes no menus to read"
            : $"Saved {count} menu items for {_appName}. Open Menu Search again.");
    }
}

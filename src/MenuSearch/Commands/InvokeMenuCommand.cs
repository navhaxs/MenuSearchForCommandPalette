// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Threading.Tasks;
using MenuSearch.Core;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace MenuSearch;

internal sealed partial class InvokeMenuCommand : InvokableCommand
{
    // A command that opens a modal dialog can block the invoking call; past this we assume it ran.
    private static readonly TimeSpan InvokeWait = TimeSpan.FromSeconds(1);

    private readonly IntPtr _window;
    private readonly MenuCommand _command;

    public InvokeMenuCommand(IntPtr window, MenuCommand command)
    {
        _window = window;
        _command = command;
        Name = "Run menu item";
    }

    /// <summary>
    /// Scanning can leave another window in front, and when the palette dismisses Windows hands focus to whatever is
    /// next. Once the palette has gone, put the app the command ran in back in front.
    /// </summary>
    private void ReturnFocusToApp()
    {
        var window = _window;
        _ = Task.Delay(150).ContinueWith(_ => Trace.Log($"focus returned to app={FocusGuard.RestoreToApp(window)}"), TaskScheduler.Default);
    }

    public override ICommandResult Invoke()
    {
        Trace.Log($"Invoke start window={_window} path='{_command.DisplayPath}'");
        var run = Task.Run(() => MenuInvoker.Invoke(_window, _command));
        if (!run.Wait(InvokeWait))
        {
            Trace.Log("Invoke still running after wait; dismissing");
            ReturnFocusToApp();
            return CommandResult.Dismiss();
        }

        Trace.Log($"Invoke finished result={run.Result}");
        if (!run.Result)
        {
            return CommandResult.ShowToast("Menu item no longer available");
        }

        ReturnFocusToApp();
        return CommandResult.Dismiss();
    }
}

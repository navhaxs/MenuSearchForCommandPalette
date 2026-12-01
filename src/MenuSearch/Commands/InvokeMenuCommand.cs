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

    public override ICommandResult Invoke()
    {
        Trace.Log($"Invoke start window={_window} path='{_command.DisplayPath}'");
        var run = Task.Run(() => MenuInvoker.Invoke(_window, _command));
        if (!run.Wait(InvokeWait))
        {
            Trace.Log("Invoke still running after wait; dismissing");
            return CommandResult.Dismiss();
        }

        Trace.Log($"Invoke finished result={run.Result}");
        return run.Result ? CommandResult.Dismiss() : CommandResult.ShowToast("Menu item no longer available");
    }
}

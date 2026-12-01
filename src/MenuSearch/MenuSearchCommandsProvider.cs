// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

// Scaffold notes (Task 1): generated from microsoft/PowerToys
// src/modules/cmdpal/ExtensionTemplate/TemplateCmdPalExtension.
// TFM net10.0-windows10.0.26100.0, Microsoft.CommandPalette.Extensions 0.11.260520004,
// IsAotCompatible=true, PublishTrimmed=true in Release (trimming warnings are errors in Debug analyzers only).
// Consequence: Core avoids reflection-heavy libs (see ledger ruling on UIA library).
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace MenuSearch;

public partial class MenuSearchCommandsProvider : CommandProvider
{
    private readonly ICommandItem[] _commands;

    public MenuSearchCommandsProvider()
    {
        MenuSearch.Core.Diagnostics.Sink = Trace.Log;
        DisplayName = "Menu Search";
        Icon = IconHelpers.FromRelativePath("Assets\\MenuSearch.png");
        _commands = [
            new CommandItem(new MenuSearchPage())
            {
                Title = "Search Menu Items",
                Subtitle = "Search the menus of the active app",
            },
        ];
    }

    public override ICommandItem[] TopLevelCommands()
    {
        return _commands;
    }
}

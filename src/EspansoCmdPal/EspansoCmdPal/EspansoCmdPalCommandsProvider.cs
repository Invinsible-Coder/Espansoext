// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using EspansoCmdPal.Commands;
using EspansoCmdPal.Core.Cli;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace EspansoCmdPal;

public partial class EspansoCmdPalCommandsProvider : CommandProvider
{
    private readonly ICommandItem[] _commands;
    private readonly SettingsManager _settingsManager = new();
    private readonly IEspansoCli _cli = new EspansoCli();

    public EspansoCmdPalCommandsProvider()
    {
        DisplayName = "Espanso";
        Icon = IconHelpers.FromRelativePath("Assets\\ExtensionIcon.png");
        _commands = [
            new CommandItem(new EspansoCmdPalPage(_cli))
            {
                Title = DisplayName,
                MoreCommands = [
                    new CommandContextItem(new RestartEspansoCommand(_cli)),
                    new CommandContextItem(_settingsManager.Settings.SettingsPage),
                ],
            },
        ];

        Settings = _settingsManager.Settings;
    }

    public override ICommandItem[] TopLevelCommands()
    {
        return _commands;
    }
}

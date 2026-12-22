// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using EspansoCmdPal.Core.Cli;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace EspansoCmdPal.Commands;

internal sealed partial class RestartEspansoCommand : InvokableCommand
{
    private readonly IEspansoCli _cli;
    private readonly Action? _onRestarted;

    public RestartEspansoCommand(IEspansoCli? cli = null, Action? onRestarted = null)
    {
        _cli = cli ?? new EspansoCli();
        _onRestarted = onRestarted;
        Name = "Restart Espanso";
        Icon = new IconInfo("\uE72C");
    }

    public override ICommandResult Invoke()
    {
        try
        {
            var result = Task.Run(() => _cli.RestartAsync()).GetAwaiter().GetResult();
            if (result.Succeeded)
            {
                _onRestarted?.Invoke();
                return CommandResult.ShowToast("Espanso restarted.");
            }

            var detail = !string.IsNullOrWhiteSpace(result.StandardError)
                ? result.StandardError.Trim()
                : !string.IsNullOrWhiteSpace(result.StandardOutput)
                    ? result.StandardOutput.Trim()
                    : $"exit code {result.ExitCode}";

            return CommandResult.ShowToast($"Failed to restart Espanso: {detail}");
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or TimeoutException or OperationCanceledException or InvalidOperationException or ArgumentException)
        {
            return CommandResult.ShowToast($"Failed to restart Espanso: {ex.Message}");
        }
    }
}

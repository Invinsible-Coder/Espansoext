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

internal sealed partial class OpenEspansoSearchCommand : InvokableCommand
{
    private readonly IEspansoCli _cli;

    public OpenEspansoSearchCommand(IEspansoCli? cli = null)
    {
        _cli = cli ?? new EspansoCli();
        Name = "Open built-in Espanso search";
        Icon = new IconInfo("\uE721");
    }

    public override ICommandResult Invoke()
    {
        try
        {
            var result = Task.Run(() => _cli.OpenSearchAsync()).GetAwaiter().GetResult();
            if (result.Succeeded)
            {
                return CommandResult.Dismiss();
            }

            var detail = !string.IsNullOrWhiteSpace(result.StandardError)
                ? result.StandardError.Trim()
                : !string.IsNullOrWhiteSpace(result.StandardOutput)
                    ? result.StandardOutput.Trim()
                    : $"exit code {result.ExitCode}";

            return CommandResult.ShowToast($"Failed to open Espanso search: {detail}");
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or TimeoutException or OperationCanceledException or InvalidOperationException or ArgumentException)
        {
            return CommandResult.ShowToast($"Failed to open Espanso search: {ex.Message}");
        }
    }
}

// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using EspansoCmdPal.Commands;
using EspansoCmdPal.Core.Cli;
using EspansoCmdPal.Core.Config;
using EspansoCmdPal.Core.Models;
using EspansoCmdPal.Core.Storage;
using EspansoCmdPal.Helpers;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace EspansoCmdPal;

internal sealed partial class EspansoCmdPalPage : ListPage
{
    private readonly IEspansoPathResolver _pathResolver;
    private readonly IMatchRepository _matchRepository;
    private readonly IEspansoCli _cli;
    private readonly object _cacheLock = new();

    private IListItem[]? _cachedItems;

    public EspansoCmdPalPage()
        : this(new EspansoCli(), pathResolver: null, matchRepository: null)
    {
    }

    public EspansoCmdPalPage(
        IEspansoCli cli,
        IEspansoPathResolver? pathResolver = null,
        IMatchRepository? matchRepository = null)
    {
        _cli = cli ?? throw new ArgumentNullException(nameof(cli));
        _pathResolver = pathResolver ?? new EspansoPathResolver(_cli);
        _matchRepository = matchRepository ?? new MatchRepository();

        Icon = IconHelpers.FromRelativePath("Assets\\ExtensionIcon.png");
        Title = "Espanso";
        Name = "Open";
    }

    public override IListItem[] GetItems()
    {
        lock (_cacheLock)
        {
            if (_cachedItems is not null)
            {
                return _cachedItems;
            }
        }

        var items = BuildItems();
        lock (_cacheLock)
        {
            _cachedItems = items;
        }

        return items;
    }

    private void ReloadItems()
    {
        lock (_cacheLock)
        {
            _cachedItems = null;
        }

        RaiseItemsChanged();
    }

    private IListItem[] BuildItems()
    {
        var openSearchCommand = new OpenEspansoSearchCommand(_cli);
        var restartCommand = new RestartEspansoCommand(_cli, onRestarted: ReloadItems);
        var reloadCommand = new AnonymousCommand(ReloadItems)
        {
            Name = "Reload matches",
            Icon = new IconInfo("\uE895"),
            Result = CommandResult.KeepOpen(),
        };

        var items = new List<IListItem>
        {
            new ListItem(openSearchCommand)
            {
                Title = "Open built-in Espanso search",
                Subtitle = "Opens Espanso's built-in search bar (espanso cmd search)",
                Icon = new IconInfo("\uE721"),
            },
            new ListItem(reloadCommand)
            {
                Title = "Reload matches",
                Subtitle = "Re-scan Espanso YAML match files from disk",
                Icon = new IconInfo("\uE895"),
            },
            new ListItem(restartCommand)
            {
                Title = "Restart Espanso",
                Subtitle = "Runs 'espanso restart' and refreshes matches",
                Icon = new IconInfo("\uE72C"),
            },
        };

        try
        {
            var paths = Task.Run(() => _pathResolver.ResolveAsync()).GetAwaiter().GetResult();
            var matchDir = paths.MatchDirectory;
            var loadResult = Task.Run(() => _matchRepository.LoadAllWithDiagnosticsAsync(matchDir)).GetAwaiter().GetResult();

            var matchCount = 0;
            foreach (var (filePath, matchFile) in loadResult.Files)
            {
                var fileName = Path.GetFileName(filePath);
                foreach (var match in matchFile.Matches)
                {
                    items.Add(CreateMatchItem(match, fileName, restartCommand));
                    matchCount++;
                }
            }

            if (loadResult.Diagnostics.Count > 0)
            {
                var errorCount = 0;
                var diagnosticLines = new List<string>(loadResult.Diagnostics.Count);
                foreach (var diagnostic in loadResult.Diagnostics)
                {
                    if (diagnostic.IsError)
                    {
                        errorCount++;
                    }

                    var label = diagnostic.IsError ? "Error" : "Skipped";
                    diagnosticLines.Add($"- **{label}** `{Path.GetFileName(diagnostic.FilePath)}`: {diagnostic.Reason}");
                }

                var summary = errorCount > 0
                    ? $"{errorCount} file error(s), {loadResult.Diagnostics.Count - errorCount} skipped"
                    : $"{loadResult.Diagnostics.Count} metadata file(s) skipped";

                items.Add(new ListItem(new NoOpCommand())
                {
                    Title = $"File diagnostics ({loadResult.Diagnostics.Count})",
                    Subtitle = summary,
                    Icon = new IconInfo(errorCount > 0 ? "\uE7BA" : "\uE946"),
                    Details = new Details
                    {
                        Title = "Espanso Match File Diagnostics",
                        Body = string.Join("\n", diagnosticLines),
                    },
                });
            }

            if (matchCount == 0)
            {
                var checkedPaths = paths.CheckedMatchDirectories.Count > 0
                    ? string.Join("; ", paths.CheckedMatchDirectories)
                    : matchDir;
                var subtitle = paths.CliDiagnostic is null
                    ? $"Checked: {checkedPaths}"
                    : $"CLI fallback: {paths.CliDiagnostic} | Checked: {checkedPaths}";

                var detailLines = new List<string>
                {
                    $"**Selected source:** `{paths.Source}`",
                    $"**Selected match directory:** `{matchDir}`",
                };
                if (paths.CliDiagnostic is not null)
                {
                    detailLines.Add($"**CLI diagnostic:** {paths.CliDiagnostic}");
                }

                detailLines.Add("**Checked directories:**");
                foreach (var dir in paths.CheckedMatchDirectories)
                {
                    detailLines.Add($"- `{dir}`");
                }

                items.Add(new ListItem(new NoOpCommand())
                {
                    Title = "No Espanso matches found",
                    Subtitle = subtitle,
                    Icon = new IconInfo("\uE946"),
                    Details = new Details
                    {
                        Title = "Espanso Path Diagnostics",
                        Body = string.Join("\n", detailLines),
                    },
                });
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or TimeoutException)
        {
            items.Add(new ListItem(new NoOpCommand())
            {
                Title = "Failed to load Espanso matches",
                Subtitle = ex.Message,
                Icon = new IconInfo("\uE783"),
            });
        }

        return items.ToArray();
    }

    private static ListItem CreateMatchItem(EspansoMatch match, string fileName, RestartEspansoCommand restartCommand)
    {
        var summary = EspansoMatchItemHelper.Describe(match, fileName);

        ICommand primaryCommand = summary.CanCopyReplacement
            ? new CopyTextCommand(match.Replace!)
            : new NoOpCommand();

        var moreCommands = new List<IContextItem>();
        if (summary.PrimaryTrigger is not null)
        {
            moreCommands.Add(new CommandContextItem(new CopyTextCommand(summary.PrimaryTrigger))
            {
                Title = "Copy trigger",
            });
        }

        moreCommands.Add(new CommandContextItem(restartCommand));

        return new ListItem(primaryCommand)
        {
            Title = summary.Title,
            Subtitle = summary.Subtitle,
            Icon = new IconInfo(summary.IsReadOnly ? "\uE72E" : "\uE8C8"),
            Tags = summary.IsReadOnly
                ? [new Tag("Read-only") { Foreground = ColorHelpers.FromRgb(230, 126, 34) }]
                : [],
            MoreCommands = moreCommands.ToArray(),
        };
    }
}

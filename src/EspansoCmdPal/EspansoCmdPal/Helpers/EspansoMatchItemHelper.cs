// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Helpers;

internal sealed record EspansoMatchSummary(
    string Title,
    string Subtitle,
    bool IsReadOnly,
    bool CanCopyReplacement,
    IReadOnlyList<string> ReadOnlyReasons,
    string? PrimaryTrigger);

internal static class EspansoMatchItemHelper
{
    private static readonly string[] ReadOnlyKeys = ["vars", "filter_exec", "filter_title"];

    public static EspansoMatchSummary Describe(EspansoMatch match, string sourceFileName)
    {
        ArgumentNullException.ThrowIfNull(match);

        var triggers = match.GetAllTriggers();
        var triggerLabel = triggers.Count > 0 ? string.Join(", ", triggers) : null;
        var primaryTrigger = triggers.Count > 0 ? triggers[0] : null;

        var title = !string.IsNullOrWhiteSpace(match.Label)
            ? match.Label!
            : triggerLabel ?? match.Regex ?? "(unnamed match)";

        var reasons = new List<string>();
        foreach (var key in ReadOnlyKeys)
        {
            if (match.ExtraProperties.ContainsKey(key))
            {
                reasons.Add(key);
            }
        }

        var hasStaticReplace = !string.IsNullOrEmpty(match.Replace);
        if (!hasStaticReplace)
        {
            reasons.Add(match.ExtraProperties.ContainsKey("form") ? "form" : "no static replace");
        }

        var isReadOnly = reasons.Count > 0;
        var canCopyReplacement = !isReadOnly && hasStaticReplace;

        var subtitleParts = new List<string>(3);
        if (triggerLabel is not null && !string.Equals(title, triggerLabel, StringComparison.Ordinal))
        {
            subtitleParts.Add(triggerLabel);
        }
        else if (!string.IsNullOrEmpty(match.Regex) && !string.Equals(title, match.Regex, StringComparison.Ordinal))
        {
            subtitleParts.Add($"regex: {match.Regex}");
        }

        if (isReadOnly)
        {
            subtitleParts.Add($"Read-only ({string.Join(", ", reasons)})");
        }
        else if (hasStaticReplace)
        {
            subtitleParts.Add(FormatSingleLine(match.Replace!));
        }

        if (!string.IsNullOrWhiteSpace(sourceFileName))
        {
            subtitleParts.Add(sourceFileName);
        }

        return new EspansoMatchSummary(
            title,
            string.Join(" · ", subtitleParts),
            isReadOnly,
            canCopyReplacement,
            reasons,
            primaryTrigger);
    }

    private static string FormatSingleLine(string value)
    {
        var collapsed = value
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();

        const int maxLength = 80;
        return collapsed.Length > maxLength
            ? string.Concat(collapsed.AsSpan(0, maxLength - 1), "…")
            : collapsed;
    }
}

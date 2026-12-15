using System.Text.RegularExpressions;
using MemoDesk.Core.Models;

namespace MemoDesk.Updater;

public static partial class ChangelogParser
{
    [GeneratedRegex(@"^##\s+\[(?<ver>[^\]]+)\]\s*-\s*(?<date>.+)$", RegexOptions.Multiline)]
    private static partial Regex VersionHeaderRegex();

    public static IReadOnlyList<ReleaseChangelogEntry> ParseAll(string markdown)
    {
        var list = new List<ReleaseChangelogEntry>();
        if (string.IsNullOrWhiteSpace(markdown)) return list;

        var matches = VersionHeaderRegex().Matches(markdown);
        for (var i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            var ver = m.Groups["ver"].Value.Trim().TrimStart('v', 'V');
            var start = m.Index + m.Length;
            var end = i + 1 < matches.Count ? matches[i + 1].Index : markdown.Length;
            var body = markdown[start..end];

            list.Add(new ReleaseChangelogEntry(
                ver,
                m.Groups["date"].Value.Trim(),
                ExtractSection(body, "Added"),
                ExtractSection(body, "Changed"),
                ExtractSection(body, "Fixed")));
        }

        return list;
    }

    public static ReleaseChangelogEntry? ParseVersion(string markdown, string targetVersion)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return null;
        var normalizedTarget = targetVersion.Trim().TrimStart('v', 'V');

        var matches = VersionHeaderRegex().Matches(markdown);
        for (var i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            var ver = m.Groups["ver"].Value.Trim().TrimStart('v', 'V');
            if (!ver.Equals(normalizedTarget, StringComparison.OrdinalIgnoreCase))
                continue;

            var start = m.Index + m.Length;
            var end = i + 1 < matches.Count ? matches[i + 1].Index : markdown.Length;
            var body = markdown[start..end];

            var added = ExtractSection(body, "Added");
            var changed = ExtractSection(body, "Changed");
            var fixedList = ExtractSection(body, "Fixed");

            return new ReleaseChangelogEntry(ver, m.Groups["date"].Value.Trim(), added, changed, fixedList);
        }

        return null;
    }

    private static IReadOnlyList<string> ExtractSection(string body, string sectionName)
    {
        var items = new List<string>();
        var lines = body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var inSection = false;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                inSection = line[4..].Trim().Equals(sectionName, StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inSection && line.StartsWith("- ", StringComparison.Ordinal))
            {
                items.Add(line[2..].Trim());
            }
        }

        return items;
    }
}

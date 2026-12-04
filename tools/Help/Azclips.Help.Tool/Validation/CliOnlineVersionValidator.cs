// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Core.Cli.Help;

namespace Azclips.Help.Tool.Validation;

public sealed class CliOnlineVersionValidator(CliHelpOnlineVersion onlineVersions)
{
    public ValidationReport Validate(string repoRoot, IReadOnlySet<string> rootCommands)
    {
        var report = new ValidationReport();
        var helpRoot = HelpPaths.CliHelpDocsRoot(repoRoot);
        if (!Directory.Exists(helpRoot))
        {
            report.AddError(ProblemIds.MD_ExtensionsDirMissing, $"CLI help directory not found: {helpRoot}");
            return report;
        }

        foreach (var file in Directory.EnumerateFiles(helpRoot, "*.md", SearchOption.AllDirectories)
                     .OrderBy(static path => path, StringComparer.Ordinal))
        {
            var relativePath = Path.GetRelativePath(repoRoot, file);
            (string CommandPath, bool IsGroup) topic;
            try
            {
                topic = onlineVersions.GetTopic(Path.GetRelativePath(helpRoot, file), rootCommands);
            }
            catch (ArgumentException ex) when (ex.ParamName == "commandPath")
            {
                report.AddError(ProblemIds.CLI_InvalidOnlineVersion,
                    $"Cannot determine online help topic: {ex.Message}", relativePath);
                continue;
            }

            report.Merge(ValidateContent(
                File.ReadAllText(file), relativePath, topic.CommandPath, topic.IsGroup));
        }

        return report;
    }

    public ValidationReport ValidateContent(string content, string filePath, string commandPath, bool isGroup)
    {
        var report = new ValidationReport();
        string? actual;
        try
        {
            actual = CliHelpOnlineVersion.ReadContent(content);
        }
        catch (FormatException ex)
        {
            report.AddError(ProblemIds.CLI_InvalidOnlineVersion, ex.Message, filePath);
            return report;
        }

        var expected = onlineVersions.GetUrl(commandPath, isGroup);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            var expectedDisplay = expected is null ? "<empty: no published destination>" : $"'{expected}'";
            var actualDisplay = actual is null ? "<missing or empty>" : $"'{actual}'";
            var verb = commandPath.Split(' ')[0];
            report.AddError(
                ProblemIds.CLI_InvalidOnlineVersion,
                $"Expected online version {expectedDisplay}; found {actualDisplay}. " +
                $"Run 'dotnet run --project tools/Help/Azclips.Help.Tool -- --update-online-version {verb}' from the repository root.",
                filePath);
        }

        if (onlineVersions.GetExceptionReason(commandPath) is { } reason)
        {
            report.AddWarning(ProblemIds.CLI_OnlineVersionUnavailable, $"az {commandPath}: {reason}", filePath);
        }

        return report;
    }
}

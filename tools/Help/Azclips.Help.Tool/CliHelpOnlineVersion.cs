// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text.Json;
using System.Text.RegularExpressions;
using Azclips.Help.Tool.Validation;
using Core.Cli.Help;

namespace Azclips.Help.Tool;

public sealed class CliHelpOnlineVersion
{
    private static readonly Regex s_frontmatter = new(
        @"\A(?:[^\S\n]*\n)*---(?<newline>\r?\n)(?<fields>.*?)^---(?:\r?\n|\z)",
        RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex s_field = new(
        @"^[ \t]*online version[ \t]*:[^\r\n]*",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly string _baseUrl;
    private readonly string _moniker;
    private readonly Dictionary<string, string> _exceptions;

    private CliHelpOnlineVersion(string baseUrl, string moniker, Dictionary<string, string> exceptions)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _moniker = moniker;
        _exceptions = exceptions;
    }

    public static CliHelpOnlineVersion Load(string repoRoot)
    {
        var path = Path.Combine(repoRoot, "build", "cli-docs-sync.config.json");
        using var config = JsonDocument.Parse(File.ReadAllText(path));
        var baseUrl = config.RootElement.GetProperty("onlineHelpBaseUrl").GetString();
        var moniker = config.RootElement.GetProperty("moniker").GetString();
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || string.IsNullOrWhiteSpace(moniker))
        {
            throw new InvalidDataException(
                $"{path} must define an absolute HTTPS onlineHelpBaseUrl without a query/fragment and a non-empty moniker.");
        }

        var exceptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in config.RootElement.GetProperty("onlineHelpExceptions").EnumerateObject())
        {
            var reason = entry.Value.GetString();
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new InvalidDataException($"Online help exception '{entry.Name}' in {path} must include a reason.");
            }

            exceptions.Add(NormalizePath(entry.Name), reason);
        }

        return new CliHelpOnlineVersion(uri.AbsoluteUri, moniker, exceptions);
    }

    public string? GetUrl(string commandPath, bool isGroup)
    {
        var normalized = NormalizePath(commandPath);
        if (_exceptions.ContainsKey(normalized))
        {
            return null;
        }

        var segments = normalized.Split(' ');
        var page = isGroup
            ? string.Join('/', segments)
            : segments.Length == 1 ? "reference-index" : string.Join('/', segments[..^1]);
        var anchor = isGroup ? string.Empty : $"#az-{string.Join('-', segments)}";
        return $"{_baseUrl}/{page}?view={Uri.EscapeDataString(_moniker)}{anchor}";
    }

    public string? GetExceptionReason(string commandPath)
        => _exceptions.GetValueOrDefault(NormalizePath(commandPath));

    public (string CommandPath, bool IsGroup) GetTopic(string relativeFile, IReadOnlySet<string> rootCommands)
    {
        var commandPath = NormalizePath(HelpCommandKey.FromHelpFileName(relativeFile));
        var isIndex = Path.GetFileName(relativeFile).Equals("index.md", StringComparison.OrdinalIgnoreCase);
        // Root executables use <verb>/index.md but publish as anchors on reference-index.
        var isGroup = isIndex && (commandPath.Contains(' ') || !rootCommands.Contains(commandPath));
        return (commandPath, isGroup);
    }

    public static string? ReadContent(string content)
    {
        var (fields, _) = GetFields(content);
        var match = s_field.Match(fields.Value);
        if (!match.Success)
        {
            return null;
        }

        var value = match.Value[(match.Value.IndexOf(':') + 1)..].Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    public static string UpdateContent(string content, string? url)
    {
        var (fields, newline) = GetFields(content);
        var field = url is null ? "online version:" : $"online version: {url}";
        var updated = s_field.IsMatch(fields.Value)
            ? s_field.Replace(fields.Value, field, 1)
            : field + newline + fields.Value;
        return content[..fields.Index] + updated + content[(fields.Index + fields.Length)..];
    }

    public int Update(string repoRoot, string verb, IReadOnlySet<string> rootCommands)
    {
        var helpRoot = HelpPaths.CliHelpDocsRoot(repoRoot);
        var helpDir = HelpPaths.CliVerbHelpDir(repoRoot, verb);
        if (!Directory.Exists(helpDir))
        {
            throw new DirectoryNotFoundException($"CLI help directory not found: {helpDir}. Scaffold the verb first.");
        }

        var changed = 0;
        foreach (var file in Directory.EnumerateFiles(helpDir, "*.md", SearchOption.AllDirectories)
                     .OrderBy(static path => path, StringComparer.Ordinal))
        {
            var topic = GetTopic(Path.GetRelativePath(helpRoot, file), rootCommands);
            var content = File.ReadAllText(file);
            string updated;
            try
            {
                updated = UpdateContent(content, GetUrl(topic.CommandPath, topic.IsGroup));
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException($"Cannot update {file}: {ex.Message}", ex);
            }

            if (!string.Equals(content, updated, StringComparison.Ordinal))
            {
                File.WriteAllText(file, updated);
                changed++;
            }

            if (GetExceptionReason(topic.CommandPath) is { } reason)
            {
                Console.WriteLine($"{Path.GetRelativePath(repoRoot, file)}: online version deliberately empty. {reason}");
            }
        }

        Console.WriteLine($"Updated online version for '{verb}': {changed} file(s) changed.");
        return 0;
    }

    private static (Group Fields, string Newline) GetFields(string content)
    {
        var frontmatter = s_frontmatter.Match(content);
        if (!frontmatter.Success)
        {
            throw new FormatException("Expected YAML frontmatter at the start of the help document.");
        }

        var fields = frontmatter.Groups["fields"];
        if (s_field.Matches(fields.Value).Count > 1)
        {
            throw new FormatException("Expected at most one online version field.");
        }

        return (fields, frontmatter.Groups["newline"].Value);
    }

    private static string NormalizePath(string commandPath)
    {
        var normalized = string.Join(' ', commandPath.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        if (!Regex.IsMatch(normalized, @"\A[a-z0-9][a-z0-9-]*(?: [a-z0-9][a-z0-9-]*)*\z", RegexOptions.CultureInvariant))
        {
            throw new ArgumentException($"Invalid CLI help command path '{commandPath}'.", nameof(commandPath));
        }

        return normalized;
    }
}

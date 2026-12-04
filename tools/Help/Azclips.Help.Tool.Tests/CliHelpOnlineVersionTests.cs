// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Help.Tool.Validation;
using Core.Abstractions;
using Core.Cli.Help;

namespace Azclips.Help.Tool.Tests;

public class CliHelpOnlineVersionTests
{
    [Theory]
    [InlineData("vm", true, "vm")]
    [InlineData("vm list", false, "vm#az-vm-list")]
    [InlineData("network vnet subnet", true, "network/vnet/subnet")]
    [InlineData("network vnet subnet list", false, "network/vnet/subnet#az-network-vnet-subnet-list")]
    [InlineData("login", false, "reference-index#az-login")]
    public void GetUrl_MapsPublishedPageAndAnchor(string commandPath, bool isGroup, string destination)
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        var parts = destination.Split('#');
        var expected = $"https://learn.microsoft.com/cli/azure/{parts[0]}?view=azure-cli-preview"
            + (parts.Length == 1 ? string.Empty : $"#{parts[1]}");

        Assert.Equal(expected, policy.GetUrl(commandPath, isGroup));
    }

    [Theory]
    [InlineData("\n", false)]
    [InlineData("\r\n", true)]
    public void ScaffoldValidateUpdate_PreservesAuthoredContentAndIsIdempotent(string newline, bool includeField)
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        var index = new StubExtensionIndex("vm list");
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validator = new CliOnlineVersionValidator(policy);

        Scaffolder.Scaffold(temp.Path, "vm", index);
        Assert.False(validator.Validate(temp.Path, roots).HasErrors);

        var file = Path.Combine(temp.Path, "src", "CLI", "Help", "Docs", "vm", "list.md");
        var content = string.Join(newline,
            "---", "summary: Authored summary.", "schema: 1.0.0",
            includeField ? "online version: https://wrong.example/page" : "status: ga",
            "---", "", "Description: Keep this prose.", "",
            "### Authored example", "```bash", "az vm list", "```", "");
        File.WriteAllText(file, content);

        // Scaffolding never rewrites an existing document, even when its URL needs repair.
        Scaffolder.Scaffold(temp.Path, "vm", index);
        Assert.Equal(content, File.ReadAllText(file));
        var error = Assert.Single(validator.Validate(temp.Path, roots).Errors);
        Assert.Equal(ProblemIds.CLI_InvalidOnlineVersion, error.ProblemId);
        Assert.Equal(Path.GetRelativePath(temp.Path, file), error.FilePath);
        Assert.Contains(
            "Run 'dotnet run --project tools/Help/Azclips.Help.Tool -- --update-online-version vm' from the repository root.",
            error.Message);

        Assert.Equal(0, policy.Update(temp.Path, "vm", roots));
        var updated = File.ReadAllText(file);
        var urlField = $"online version: {policy.GetUrl("vm list", isGroup: false)}";
        var expected = includeField
            ? content.Replace("online version: https://wrong.example/page", urlField, StringComparison.Ordinal)
            : content.Insert(("---" + newline).Length, urlField + newline);
        Assert.Equal(expected, updated);
        Assert.False(validator.Validate(temp.Path, roots).HasErrors);

        var lastWrite = File.GetLastWriteTimeUtc(file);
        policy.Update(temp.Path, "vm", roots);
        Assert.Equal(updated, File.ReadAllText(file));
        Assert.Equal(lastWrite, File.GetLastWriteTimeUtc(file));
    }

    [Theory]
    [InlineData("\n", false)]
    [InlineData("\n", true)]
    [InlineData("\r\n", false)]
    [InlineData("\r\n", true)]
    public void LeadingBlankLines_AreAcceptedAndPreservedWhenUpdating(string newline, bool includeField)
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        var prefix = newline + " \t" + newline;
        var content = prefix + string.Join(newline,
            "---", "summary: List VMs.", "schema: 1.0.0",
            includeField ? "online version: https://old.example/vm" : "status: ga",
            "---", "", "Description: Keep this prose.", "",
            "### List VMs", "```bash", "az vm list", "```", "");
        var url = policy.GetUrl("vm list", false);
        var field = $"online version: {url}";

        var updated = CliHelpOnlineVersion.UpdateContent(content, url);

        var expected = includeField
            ? content.Replace("online version: https://old.example/vm", field, StringComparison.Ordinal)
            : content.Insert(prefix.Length + ("---" + newline).Length, field + newline);
        Assert.Equal(expected, updated);
        Assert.Equal(updated, CliHelpOnlineVersion.UpdateContent(updated, url));
        Assert.Equal(url, CliHelpOnlineVersion.ReadContent(updated));
        Assert.Equal(url, FrontmatterParser.Parse(updated).Doc.OnlineVersion);
        Assert.False(new MarkdownStructureValidator().ValidateContent(updated, "vm/list.md").HasErrors);
        Assert.False(new CliOnlineVersionValidator(policy).ValidateContent(updated, "vm/list.md", "vm list", false).HasErrors);
    }

    [Theory]
    [InlineData("vm/list.old.md")]
    [InlineData("index.md")]
    public void Validate_InvalidTopicReportsFileAndContinuesScanning(string invalidRelativeFile)
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        var helpRoot = Path.Combine(temp.Path, "src", "CLI", "Help", "Docs");
        Directory.CreateDirectory(Path.Combine(helpRoot, "vm"));
        var invalidFile = Path.Combine(helpRoot, invalidRelativeFile.Replace('/', Path.DirectorySeparatorChar));
        var missingUrlFile = Path.Combine(helpRoot, "vm", "zzz.md");
        const string content = "---\nonline version:\n---\n";
        File.WriteAllText(invalidFile, content);
        File.WriteAllText(missingUrlFile, content);
        File.WriteAllText(Path.Combine(helpRoot, "vm", "list.md"),
            CliHelpOnlineVersion.UpdateContent(content, policy.GetUrl("vm list", false)));

        var report = new CliOnlineVersionValidator(policy).Validate(temp.Path, new HashSet<string>());

        Assert.Equal(2, report.Errors.Count());
        Assert.Contains(report.Errors, error =>
            error.ProblemId == ProblemIds.CLI_InvalidOnlineVersion
            && error.FilePath == Path.GetRelativePath(temp.Path, invalidFile)
            && error.Message.Contains("Invalid CLI help command path", StringComparison.Ordinal));
        Assert.Contains(report.Errors, error =>
            error.FilePath == Path.GetRelativePath(temp.Path, missingUrlFile)
            && error.Message.Contains("found <missing or empty>", StringComparison.Ordinal));
    }

    [Fact]
    public void ScaffoldAndUpdate_DistinguishRootExecutablesFromNestedGroups()
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        var index = new StubExtensionIndex("login", "network vnet subnet list");
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "login" };
        Scaffolder.Scaffold(temp.Path, "login", index);
        Scaffolder.Scaffold(temp.Path, "network", index);

        var helpRoot = Path.Combine(temp.Path, "src", "CLI", "Help", "Docs");
        var cases = new[]
        {
            ("login/index.md", "login", false),
            ("network/index.md", "network", true),
            ("network/vnet/index.md", "network vnet", true),
            ("network/vnet/subnet/index.md", "network vnet subnet", true),
            ("network/vnet/subnet/list.md", "network vnet subnet list", false),
        };
        foreach (var (relative, commandPath, isGroup) in cases)
        {
            var file = Path.Combine(helpRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.Equal((commandPath, isGroup), policy.GetTopic(file[ (helpRoot.Length + 1)..], roots));
            Assert.Equal(policy.GetUrl(commandPath, isGroup), CliHelpOnlineVersion.ReadContent(File.ReadAllText(file)));
            File.WriteAllText(file, CliHelpOnlineVersion.UpdateContent(File.ReadAllText(file), null));
        }

        Assert.Equal(cases.Length, new CliOnlineVersionValidator(policy).Validate(temp.Path, roots).Errors.Count());
        policy.Update(temp.Path, "login", roots);
        policy.Update(temp.Path, "network", roots);
        Assert.False(new CliOnlineVersionValidator(policy).Validate(temp.Path, roots).HasErrors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a URL")]
    [InlineData("http://learn.microsoft.com/cli/azure/vm?view=azure-cli-preview#az-vm-list")]
    [InlineData("https://learn.microsoft.com/cli/azure/vm?view=azure-cli-latest#az-vm-list")]
    [InlineData("https://learn.microsoft.com/cli/azure/vm/list?view=azure-cli-preview")]
    [InlineData("https://learn.microsoft.com/cli/azure/vm?view=azure-cli-preview#az-vm-show")]
    public void Validate_ReportsExpectedAndActualUrl(string actual)
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        var report = new CliOnlineVersionValidator(policy).ValidateContent(
            $"---\nonline version: {actual}\n---\n", "vm/list.md", "vm list", isGroup: false);

        var error = Assert.Single(report.Errors);
        Assert.Equal(ProblemIds.CLI_InvalidOnlineVersion, error.ProblemId);
        Assert.Contains($"Expected online version '{policy.GetUrl("vm list", false)}'", error.Message);
        Assert.Contains(actual.Length == 0 ? "found <missing or empty>" : $"found '{actual}'", error.Message);
    }

    [Theory]
    [InlineData("Description: No frontmatter.")]
    [InlineData("---\nonline version:\nONLINE VERSION: duplicate\n---\n")]
    public void MalformedFrontmatter_IsRejectedWithoutUpdating(string content)
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        Assert.Throws<FormatException>(() => CliHelpOnlineVersion.UpdateContent(content, policy.GetUrl("vm list", false)));
        var report = new CliOnlineVersionValidator(policy).ValidateContent(content, "vm/list.md", "vm list", false);
        Assert.Equal(ProblemIds.CLI_InvalidOnlineVersion, Assert.Single(report.Errors).ProblemId);
    }

    [Fact]
    public void UnpublishedIntrinsic_RequiresEmptyUrlAndReportsReason()
    {
        using var temp = new TempDirectory();
        var policy = CreatePolicy(temp.Path);
        var validator = new CliOnlineVersionValidator(policy);
        const string content = "---\nonline version:\n---\n";
        var report = validator.ValidateContent(content, "version/index.md", "version", false);
        Assert.False(report.HasErrors);
        Assert.Contains("not exported", Assert.Single(report.Warnings).Message);
        Assert.Null(policy.GetUrl("version", false));

        var incorrect = content.Replace("online version:", "online version: https://invented.example/version");
        Assert.True(validator.ValidateContent(incorrect, "version/index.md", "version", false).HasErrors);
    }

    [Fact]
    public void Load_UsesConfiguredBaseAndMonikerAndRejectsInvalidConfiguration()
    {
        using var temp = new TempDirectory();
        CreatePolicy(temp.Path);
        var configPath = Path.Combine(temp.Path, "build", "cli-docs-sync.config.json");
        var config = File.ReadAllText(configPath);
        File.WriteAllText(configPath, config.Replace("azure-cli-preview", "future-view").Replace("/cli/azure", "/cli/future"));
        Assert.Equal("https://learn.microsoft.com/cli/future/vm?view=future-view#az-vm-list",
            CliHelpOnlineVersion.Load(temp.Path).GetUrl("vm list", false));

        File.WriteAllText(configPath, config.Replace("https://learn.microsoft.com/cli/azure", "not a URL"));
        Assert.Throws<InvalidDataException>(() => CliHelpOnlineVersion.Load(temp.Path));
        File.WriteAllText(configPath, config.Replace("not exported", ""));
        Assert.Throws<InvalidDataException>(() => CliHelpOnlineVersion.Load(temp.Path));
    }

    private static CliHelpOnlineVersion CreatePolicy(string repoRoot)
    {
        Directory.CreateDirectory(Path.Combine(repoRoot, "build"));
        File.WriteAllText(Path.Combine(repoRoot, "build", "cli-docs-sync.config.json"), """
            {
              "onlineHelpBaseUrl": "https://learn.microsoft.com/cli/azure",
              "moniker": "azure-cli-preview",
              "onlineHelpExceptions": { "version": "not exported" }
            }
            """);
        return CliHelpOnlineVersion.Load(repoRoot);
    }

    private sealed class StubExtensionIndex(params string[] commands) : IExtensionIndex
    {
        private readonly Dictionary<string, CommandMetadata> _table = commands.ToDictionary(
            key => key,
            key => new CommandMetadata(key, key, [], key, "Stub", typeof(StubExtensionIndex),
                new Dictionary<string, ParameterMetadata>(), new Dictionary<string, string>()),
            StringComparer.OrdinalIgnoreCase);

        public CommandMetadata GetCommandMetadata(string name, ClientType clientType) => _table[name];
        public IReadOnlyDictionary<string, CommandMetadata> GetCommandTable(ClientType clientType) => _table;
        public IEnumerable<CommandMetadata> GetAllCommands(ClientType clientType) => _table.Values;
    }
}

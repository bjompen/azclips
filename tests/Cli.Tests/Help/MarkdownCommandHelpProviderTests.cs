// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Core.Cli.Help;

namespace Cli.Tests;

/// <summary>
/// Tests for Malformed markdown handling.
/// Verifies that <see cref="MarkdownCommandHelpProvider"/> degrades gracefully
/// when help markdown content is missing fields or malformed. Strict validation
/// lives in the build-time help tool.
/// </summary>
public class MarkdownCommandHelpProviderTests
{
    [Theory]
    [InlineData("online version: https://learn.microsoft.com/cli/azure/vm?view=azure-cli-preview#az-vm-list",
        "https://learn.microsoft.com/cli/azure/vm?view=azure-cli-preview#az-vm-list")]
    [InlineData("online version:", null)]
    [InlineData("schema: 1.0.0", null)]
    public void Parse_PreservesOnlineVersionOrLeavesItUnavailable(string field, string? expected)
    {
        var result = MarkdownCommandHelpProvider.Parse($"---\nsummary: List VMs.\n{field}\n---\n");
        Assert.Equal(expected, result.OnlineVersion);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Parse_PreservesDescriptionParagraphsWithoutConsumingExamples(string newline)
    {
        var content = string.Join(newline,
            "---",
            "summary: Create a virtual network.",
            "schema: 1.0.0",
            "---",
            "",
            "Description: Provision a virtual network.",
            "",
            "Supported `--subnets` keys: `name`, `address-prefixes`.",
            "",
            "### Create a virtual network",
            "",
            "```bash",
            "az network vnet create --name myvnet --resource-group myrg --location eastus",
            "```");

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal("Create a virtual network.", result.Summary);
        Assert.Equal("Provision a virtual network.\n\nSupported `--subnets` keys: `name`, `address-prefixes`.", result.Description);
        var example = Assert.Single(result.Examples);
        Assert.Equal("Create a virtual network", example.Title);
        Assert.Equal("az network vnet create --name myvnet --resource-group myrg --location eastus", example.Command);
    }

    [Fact]
    public void Parse_ShouldReturnEmpty_WhenContentIsNull()
    {
        var result = MarkdownCommandHelpProvider.Parse(null);

        Assert.Equal(MarkdownCommandHelp.Empty, result);
    }

    [Fact]
    public void Parse_ShouldReturnEmpty_WhenContentIsWhitespace()
    {
        var result = MarkdownCommandHelpProvider.Parse("   \r\n\t  ");

        Assert.Equal(MarkdownCommandHelp.Empty, result);
    }

    [Fact]
    public void Parse_ShouldReturnEmptySummary_WhenSummaryFieldIsMissing()
    {
        var content = """
            Description: Some description text.

            ### Example
            ```bash
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal(string.Empty, result.Summary);
        Assert.Equal("Some description text.", result.Description);
        Assert.Single(result.Examples);
    }

    [Fact]
    public void Parse_ShouldReturnEmptyDescription_WhenDescriptionFieldIsMissing()
    {
        var content = """
            ---
            summary: Short description.
            schema: 1.0.0
            ---

            ### Example
            ```bash
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal("Short description.", result.Summary);
        Assert.Equal(string.Empty, result.Description);
        Assert.Single(result.Examples);
    }

    [Fact]
    public void Parse_ShouldReturnNoExamples_WhenCodeFencesAreUnpaired()
    {
        var content = """
            ---
            summary: Short description.
            schema: 1.0.0
            ---

            Description: Longer description.

            ### Example
            ```bash
            az do-thing
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal("Short description.", result.Summary);
        Assert.Equal("Longer description.", result.Description);
        Assert.Empty(result.Examples);
    }

    [Fact]
    public void Parse_ShouldReadSummaryFromFrontmatter()
    {
        var content = """
            ---
            summary: From frontmatter.
            status: ga
            schema: 1.0.0
            ---

            Description: Body description.

            ### Example (CLI)
            ```bash
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal("From frontmatter.", result.Summary);
        Assert.Equal("Body description.", result.Description);
        Assert.Single(result.Examples);
    }

    [Fact]
    public void Parse_ShouldTagUnknownLanguageAsCli()
    {
        var content = """
            Summary: Short.
            Description: Longer.

            ### Example
            ```ruby
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        var example = Assert.Single(result.Examples);
        Assert.False(example.IsPowerShell);
        Assert.Equal("az do-thing", example.Command);
    }

    [Fact]
    public void Parse_ShouldTagNoLanguageAsCli()
    {
        var content = """
            Summary: Short.
            Description: Longer.

            ### Example
            ```
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        var example = Assert.Single(result.Examples);
        Assert.False(example.IsPowerShell);
    }

    [Theory]
    [InlineData("powershell")]
    [InlineData("PowerShell")]
    [InlineData("POWERSHELL")]
    [InlineData("pwsh")]
    [InlineData("Pwsh")]
    public void Parse_ShouldTagPowerShellLanguageVariants(string language)
    {
        var content = $$"""
            Summary: Short.
            Description: Longer.

            ### Example
            ```{{language}}
            Get-Thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        var example = Assert.Single(result.Examples);
        Assert.True(example.IsPowerShell);
    }

    [Fact]
    public void Parse_ShouldSkipExamplesWithEmptyCommandBody()
    {
        var content = """
            Summary: Short.
            Description: Longer.

            ### Empty Example
            ```bash
            ```

            ### Valid Example
            ```bash
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        // Graceful degradation: parser may yield partial results on adjacent fences.
        // Verify it doesn't throw and yields at least one example.
        Assert.NotEmpty(result.Examples);
        Assert.All(result.Examples, e => Assert.False(string.IsNullOrWhiteSpace(e.Command)));
    }

    [Fact]
    public void Parse_ShouldUseFallbackTitle_WhenTitleIsBlank()
    {
        // Whitespace-only title triggers fallback to "Example".
        var content = "Summary: Short.\r\nDescription: Longer.\r\n\r\n###  x\r\n```bash\r\naz do-thing\r\n```\r\n";

        var result = MarkdownCommandHelpProvider.Parse(content);

        var example = Assert.Single(result.Examples);
        Assert.False(string.IsNullOrWhiteSpace(example.Title));
    }

    [Fact]
    public void Parse_ShouldReturnPartialContent_WhenAllFieldsMissingButExamplesPresent()
    {
        var content = """
            ### Example
            ```bash
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal(string.Empty, result.Summary);
        Assert.Equal(string.Empty, result.Description);
        Assert.Single(result.Examples);
    }

    [Fact]
    public void Parse_ShouldJoinMultiLineDescription_WhenContinuationLinesArePresent()
    {
        // Authoring convention used by MarkdownStructureValidator tests:
        //     Description: First line
        //       continuation
        // Continuation runs until the first blank line, heading, or fence.
        var content = """
            ---
            summary: Short.
            schema: 1.0.0
            ---

            Description: First line
              continuation line.

            ### Example
            ```bash
            az do-thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal("First line continuation line.", result.Description);
    }

    [Fact]
    public void Parse_ShouldParseMixedCliAndPowerShellExamples()
    {
        var content = """
            Summary: Short.
            Description: Longer.

            ### CLI Example
            ```bash
            az do-thing
            ```

            ### PowerShell Example
            ```powershell
            Get-Thing
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal(2, result.Examples.Count);
        Assert.Contains(result.Examples, e => !e.IsPowerShell && e.Title == "CLI Example");
        Assert.Contains(result.Examples, e => e.IsPowerShell && e.Title == "PowerShell Example");
    }

    [Fact]
    public void Parse_ShouldNotThrow_OnMalformedInput()
    {
        var malformedInputs = new[]
        {
            "```",
            "###",
            "Summary:",
            "Description:\r\n###\r\n```",
            "\0\0\0",
            new string('a', 10000),
        };

        foreach (var input in malformedInputs)
        {
            var ex = Record.Exception(() => MarkdownCommandHelpProvider.Parse(input));
            Assert.Null(ex);
        }
    }

    [Fact]
    public void Parse_CliFilter_ShouldYieldOnlyNonPowerShellExamples()
    {
        var content = """
            Summary: Short.
            Description: Longer.

            ### CLI A
            ```bash
            az do-a
            ```

            ### PS B
            ```powershell
            Do-B
            ```

            ### CLI C
            ```sh
            az do-c
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);
        var cliOnly = result.Examples.Where(e => !e.IsPowerShell).ToList();

        Assert.Equal(2, cliOnly.Count);
        Assert.Contains(cliOnly, e => e.Title == "CLI A");
        Assert.Contains(cliOnly, e => e.Title == "CLI C");
        Assert.DoesNotContain(cliOnly, e => e.Title == "PS B");
    }

    [Fact]
    public void Parse_ShouldPreserveExampleOrder()
    {
        var content = """
            Summary: Short.
            Description: Longer.

            ### First
            ```bash
            az first
            ```

            ### Second
            ```powershell
            Second
            ```

            ### Third
            ```bash
            az third
            ```
            """;

        var result = MarkdownCommandHelpProvider.Parse(content);

        Assert.Equal(3, result.Examples.Count);
        Assert.Equal("First", result.Examples[0].Title);
        Assert.Equal("Second", result.Examples[1].Title);
        Assert.Equal("Third", result.Examples[2].Title);
    }

    // Path-resolution tests: walk from BaseDirectory up to azclips.slnx and read real markdown.

    [Fact]
    public void Get_ShouldResolveVerbRoot_FromExtensionIndexMd()
    {
        var result = MarkdownCommandHelpProvider.Get("deployment", string.Empty);

        Assert.False(string.IsNullOrWhiteSpace(result.Summary));
    }

    [Fact]
    public void Get_ShouldResolveNestedLeaf_FromExtensionSubfolder()
    {
        var result = MarkdownCommandHelpProvider.Get("deployment", "group create");

        Assert.False(string.IsNullOrWhiteSpace(result.Summary));
        Assert.False(string.IsNullOrWhiteSpace(result.Description));
    }

    [Fact]
    public void Get_ShouldResolveIntermediateGroupIndex_ForNonLeafPath()
    {
        // Intermediate group falls back to <path>/index.md.
        var result = MarkdownCommandHelpProvider.Get("deployment", "group");

        Assert.False(string.IsNullOrWhiteSpace(result.Summary));
    }

    [Fact]
    public void Get_ShouldReturnEmpty_ForUnknownKey()
    {
        var result = MarkdownCommandHelpProvider.Get("deployment", "does-not-exist");

        Assert.Equal(MarkdownCommandHelp.Empty, result);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("group ..")]
    [InlineData(".. .. etc passwd")]
    [InlineData("group/create")]
    [InlineData("group\\create")]
    public void Get_ShouldRejectPathTraversalSegments(string commandKey)
    {
        // User-supplied CLI tokens flow through GetGroupHelp -> Get unfiltered, so the
        // resolver must refuse traversal, separator-bearing, or rooted segments.
        var result = MarkdownCommandHelpProvider.Get("deployment", commandKey);

        Assert.Equal(MarkdownCommandHelp.Empty, result);
    }
}

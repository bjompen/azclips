// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text.Json;
using Core.Abstractions;
using Core.Cli.Help;

namespace Cli.Tests;

public class OnlineVersionPropagationTests
{
    [Fact]
    public void PackagedMarkdown_PreservesUrlsThroughRuntimeAndSerializedArtifacts()
    {
        var verb = "online-version-" + Guid.NewGuid().ToString("N");
        var helpDir = Path.Combine(AppContext.BaseDirectory, "help", verb);
        var outputDir = Path.Combine(Path.GetTempPath(), verb);
        var rootUrl = $"https://learn.microsoft.com/cli/azure/{verb}?view=azure-cli-preview";
        var groupUrl = $"https://learn.microsoft.com/cli/azure/{verb}/item?view=azure-cli-preview";
        var commandUrl = groupUrl + $"#az-{verb}-item-list";
        try
        {
            Directory.CreateDirectory(Path.Combine(helpDir, "item"));
            File.WriteAllText(Path.Combine(helpDir, "index.md"), Markdown(rootUrl));
            File.WriteAllText(Path.Combine(helpDir, "item", "index.md"), Markdown(groupUrl));
            File.WriteAllText(Path.Combine(helpDir, "item", "list.md"), Markdown(commandUrl));
            var index = new StubExtensionIndex(verb);
            var adapter = new ExtensionIndexHelpAdapter(index.GetCommandTable(ClientType.CLI), verb);

            Assert.Equal(rootUrl, MarkdownCommandHelpProvider.Get(verb, "").OnlineVersion);
            Assert.Equal(rootUrl, adapter.GetRootGroup().OnlineVersion);
            Assert.Equal(groupUrl, adapter.GetGroupHelp([verb, "item"])?.OnlineVersion);
            var command = adapter.GetCommandHelp([verb, "item", "list"]);
            Assert.NotNull(command);
            Assert.Equal(commandUrl, command.OnlineVersion);
            var renderer = new RuntimeHelpRenderer();
            Assert.Equal(renderer.RenderCommand(command with { OnlineVersion = null }, null),
                renderer.RenderCommand(command, null));

            var manifest = ExtensionHelpManifestBuilder.BuildManifest(index, "test", verb);
            Assert.Equal(rootUrl, manifest.RootOnlineVersion);
            Assert.Equal(commandUrl, Assert.Single(manifest.Commands).OnlineVersion);
            var helpIndex = ExtensionHelpManifestBuilder.BuildIndex([manifest]);
            Assert.Equal(rootUrl, Assert.Single(helpIndex.Groups).OnlineVersion);
            Assert.Equal(commandUrl, Assert.Single(helpIndex.Commands).OnlineVersion);

            HelpArtifactWriter.WriteArtifacts(outputDir, manifest, helpIndex);
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(outputDir, "HelpManifest.json")));
            Assert.Equal(rootUrl, json.RootElement.GetProperty("rootOnlineVersion").GetString());
            Assert.Equal(commandUrl, json.RootElement.GetProperty("commands")[0].GetProperty("onlineVersion").GetString());
        }
        finally
        {
            if (Directory.Exists(helpDir))
            {
                Directory.Delete(helpDir, recursive: true);
            }
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    private static string Markdown(string url)
        => $"---\nsummary: Authored help.\nschema: 1.0.0\nonline version: {url}\n---\n\nDescription: Authored description.\n";

    private sealed class StubExtensionIndex : IExtensionIndex
    {
        private readonly Dictionary<string, CommandMetadata> _commands;

        public StubExtensionIndex(string verb)
        {
            var command = $"{verb} item list";
            _commands = new Dictionary<string, CommandMetadata>
            {
                [command] = new(command, command, [], command, "Stub", typeof(StubExtensionIndex),
                    new Dictionary<string, ParameterMetadata>(), new Dictionary<string, string>()),
            };
        }

        public CommandMetadata GetCommandMetadata(string name, ClientType clientType) => _commands[name];
        public IReadOnlyDictionary<string, CommandMetadata> GetCommandTable(ClientType clientType)
            => clientType == ClientType.CLI ? _commands : new Dictionary<string, CommandMetadata>();
        public IEnumerable<CommandMetadata> GetAllCommands(ClientType clientType) => GetCommandTable(clientType).Values;
    }
}

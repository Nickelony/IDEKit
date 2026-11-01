using System.IO;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Mcp;

namespace Nickelony.Samples;

// The agent bridge serves a catalog of its own, because the keys and the menus reach commands that an agent must not. The action commands here
// take the document as an optional path and report their result, so an agent can work on a document that is not the active one.
internal sealed partial class SampleWorkbench
{
	/// <summary>The name of the pipe that the running window and the relay agree on.</summary>
	internal const string AgentBridgeName = "nickelony-sample";

	/// <summary>The argument that starts the executable as the relay of an agent instead of as a window.</summary>
	internal const string AgentRelayArgument = "--mcp-relay";

	// The run command starts the program that the settings name, and an agent can edit the settings, so it would run anything through this
	// command. The bridge commands stay with the person who decides whether an agent connects at all.
	private static readonly HashSet<string> s_keptFromAgents =
	[
		SampleCommandIds.Run,
		SampleCommandIds.StartAgentBridge,
		SampleCommandIds.StopAgentBridge,
	];

	private CommandMcpServer? _agentBridge;

	/// <summary>The commands an agent reaches through the bridge, which <see cref="Catalog"/> holds without the ones it must not run.</summary>
	internal ICommandCatalog AgentCatalog { get; }

	/// <summary>Starts the agent bridge unless it runs, and reports in the status line when another window serves the name.</summary>
	/// <param name="name">The name of the pipe.</param>
	internal void StartAgentBridge(string name = AgentBridgeName)
	{
		if (_agentBridge is not null)
		{
			Report("The agent bridge is already running");
			return;
		}

		try
		{
			_agentBridge = CommandMcpServer.Start(name, Runner, AgentCatalog, logger: _logger);
			Report($"The agent bridge is running: an agent connects by starting this executable with {AgentRelayArgument}");
		}
		catch (IOException exception)
		{
			Report(exception.Message);
		}
	}

	private async Task StopAgentBridgeAsync()
	{
		if (_agentBridge is not { } bridge)
		{
			Report("The agent bridge is not running");
			return;
		}

		_agentBridge = null;
		await bridge.DisposeAsync();
		Report("The agent bridge stopped");
	}

	private IReadOnlyList<CommandDescriptor> CreateTargetedCommands()
	{
		return
		[
			CommandDescriptor
				.Create<ReplaceTextArguments, ChangedDocument>(SampleCommandIds.ReplaceText, CommandKind.Action, (arguments, _, _) => ReplaceTextAsync(arguments))
				.WithTitle("Replace text")
				.WithCategory("Edit"),

			CommandDescriptor
				.Create<ReplaceRangeArguments, ChangedDocument>(SampleCommandIds.ReplaceRange, CommandKind.Action, (arguments, _, _) => ReplaceRangeAsync(arguments))
				.WithTitle("Replace range")
				.WithCategory("Edit"),

			CommandDescriptor
				.Create<UndoArguments, ChangedDocument>(SampleCommandIds.Undo, CommandKind.Action, (arguments, _, _) => UndoAsync(arguments))
				.WithTitle("Undo")
				.WithCategory("Edit"),

			CommandDescriptor
				.Create<SetSelectionArguments, SelectionReading>(
					SampleCommandIds.SetSelection,
					CommandKind.Action,
					(arguments, _, _) => Task.FromResult(SetSelection(arguments))
				)
				.WithTitle("Set selection")
				.WithCategory("Edit"),
		];
	}

	// The command that a key, a menu item and an agent run. A command returns its failure, so a save that fails is Unavailable and never Completed.
	private CommandDescriptor CreateSaveCommand()
	{
		return CommandDescriptor
			.Create<SaveFileArguments, SavedFile>(
				SampleCommandIds.Save,
				CommandKind.Action,

				async (arguments, _, _) =>
				{
					SamplePane pane = RequireDocument(arguments.Path);

					if (await WriteAsync(pane) is { } failure)
						throw new CommandUnavailableException(failure);

					return new SavedFile(pane.FilePath, VersionOf(pane));
				}
			)
			.WithTitle("Save")
			.WithCategory("File");
	}

	private CommandDescriptor CreateSaveAllCommand()
	{
		return CommandDescriptor
			.Create<SavedFiles>(SampleCommandIds.SaveAll, CommandKind.Action, async (_, _) => new SavedFiles(await SaveAllAsync()))
			.WithTitle("Save all")
			.WithCategory("File");
	}

	private async Task<ChangedDocument> ReplaceTextAsync(ReplaceTextArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		await RequireVersionAsync(pane, arguments.ExpectedVersion);

		string text = pane.Editor.Text;
		int offset = arguments.OldText.Length == 0 ? -1 : text.IndexOf(arguments.OldText, StringComparison.Ordinal);

		if (offset < 0)
			throw new CommandUnavailableException($"{pane.Title} does not contain that text. Read it again.");

		if (text.IndexOf(arguments.OldText, offset + 1, StringComparison.Ordinal) >= 0)
			throw new CommandUnavailableException($"{pane.Title} contains that text more than once. Include more of its surroundings.");

		return await ReplaceAsync(pane, offset, arguments.OldText.Length, arguments.NewText);
	}

	private async Task<ChangedDocument> ReplaceRangeAsync(ReplaceRangeArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		await RequireVersionAsync(pane, arguments.ExpectedVersion);
		RequireRange(pane, arguments.Offset, arguments.Length);

		return await ReplaceAsync(pane, arguments.Offset, arguments.Length, arguments.Text);
	}

	private async Task<ChangedDocument> ReplaceAsync(SamplePane pane, int offset, int length, string text)
	{
		pane.Editor.Document.Replace(offset, length, text);

		return await PublishChangeAsync(pane);
	}

	private Task<ChangedDocument> UndoAsync(UndoArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		if (!pane.Editor.CanUndo)
			throw new CommandUnavailableException($"{pane.Title} has nothing to undo.");

		pane.Editor.Undo();

		return PublishChangeAsync(pane);
	}

	private async Task<ChangedDocument> PublishChangeAsync(SamplePane pane)
	{
		await _documents.PublishAsync(pane.FilePath);

		return new ChangedDocument(pane.FilePath, VersionOf(pane), pane.Editor.Document.TextLength);
	}

	// The check needs the store to hold what the editor shows, or it would compare the text from before the last pause in typing.
	private async Task RequireVersionAsync(SamplePane pane, long? expected)
	{
		await _documents.PublishAsync(pane.FilePath);

		if (expected is { } wanted && VersionOf(pane) is { } version && version != wanted)
			throw new CommandUnavailableException($"{pane.Title} is at version {version}, not {wanted}. Read it again.");
	}

	private SelectionReading SetSelection(SetSelectionArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		RequireRange(pane, arguments.Offset, arguments.Length);
		pane.Editor.Select(arguments.Offset, arguments.Length);

		return ReadSelection(new ReadSelectionArguments(pane.FilePath));
	}

	private long? VersionOf(SamplePane pane) => _documents.TryGetVersion(pane.FilePath, out long version) ? version : null;

	private static void RequireRange(SamplePane pane, int offset, int length)
	{
		int textLength = pane.Editor.Document.TextLength;

		if (offset < 0 || length < 0 || offset > textLength || length > textLength - offset)
			throw new CommandUnavailableException($"The range at {offset} with length {length} is outside {pane.Title}, which has {textLength} characters.");
	}
}

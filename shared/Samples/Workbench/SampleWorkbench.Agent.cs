using System.IO;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Mcp;

namespace Nickelony.Samples;

// The agent bridge reaches the commands of the window that the rule below allows, because the keys and the menus reach commands that an agent
// must not. The action commands here take the document as an optional path and report their result, so an agent can work on a document that is
// not the active one. Every command an agent reaches carries a description that says what it does and when to prefer it.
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

	// What the tools cannot say about this application: how its text is counted, and which way to edit.
	private const string AgentInstructions =
		"Offsets and lengths count UTF-16 code units from 0, as document.read reports them. Edit a document with edit.replaceText, which finds the "
		+ "text to replace and needs no offsets, and read the document again with document.read before the next edit. An edit leaves the file unsaved, "
		+ "so call file.save when the changes are final.";

	private CommandMcpServer? _agentBridge;

	/// <summary>Whether an agent reaches a command through the bridge: every command of <see cref="Catalog"/> except the ones it must not run.</summary>
	internal static bool IsExposedToAgents(CommandDescriptor command) => !s_keptFromAgents.Contains(command.Id);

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
			_agentBridge = CommandMcpServer.Start(
				name,
				Runner,
				IsExposedToAgents,
				new CommandMcpServerOptions { Instructions = AgentInstructions },
				_logger
			);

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
				.WithCategory("Edit")
				.WithDescription(
					"The safe way to edit an open document: replaces one occurrence of a text as one undo step and leaves the file unsaved. The text to find must "
						+ "occur exactly once, so the edit needs no offsets and cannot land on other text. Prefer it to edit.replaceRange."
				),

			CommandDescriptor
				.Create<ReplaceRangeArguments, ChangedDocument>(SampleCommandIds.ReplaceRange, CommandKind.Action, (arguments, _, _) => ReplaceRangeAsync(arguments))
				.WithTitle("Replace range")
				.WithCategory("Edit")
				.WithDescription(
					"Replaces a range of an open document by offsets, as one undo step, and leaves the file unsaved. Prefer edit.replaceText, which needs no "
						+ "offsets: an offset that is wrong but in range replaces other text with no error. Use this only for a range that no unique text names, "
						+ "and pass expectedVersion from document.read. Offsets are zero-based UTF-16 code units."
				),

			CommandDescriptor
				.Create<DocumentArguments, ChangedDocument>(SampleCommandIds.Undo, CommandKind.Action, (arguments, _, _) => UndoAsync(arguments))
				.WithTitle("Undo")
				.WithCategory("Edit")
				.WithDescription(
					"Undoes the last change of an open document, such as the last edit.replaceText. One command run is one undo step, and the file stays unsaved."
				),

			CommandDescriptor
				.Create<SetSelectionArguments, SelectionReading>(
					SampleCommandIds.SetSelection,
					CommandKind.Action,
					(arguments, _, _) => Task.FromResult(SetSelection(arguments))
				)
				.WithTitle("Set selection")
				.WithCategory("Edit")
				.WithDescription(
					"Selects a range of an open document and leaves the caret at its end, to show the person a range or to aim a command that acts on the "
						+ "selection. It changes no text. Offsets are zero-based UTF-16 code units, as document.read reports them."
				),
		];
	}

	// The command that a key, a menu item and an agent run. A command returns its failure, so a save that fails is Unavailable and never Completed.
	private CommandDescriptor CreateSaveCommand()
	{
		return CommandDescriptor
			.Create<DocumentArguments, SavedFile>(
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
			.WithCategory("File")
			.WithDescription(
				"Writes an open document to its file and returns its path and version. Edits leave the file unsaved, so save when the changes are final. "
					+ "A save that fails is unavailable, with the reason."
			);
	}

	private CommandDescriptor CreateSaveAllCommand()
	{
		return CommandDescriptor
			.Create<SavedFiles>(SampleCommandIds.SaveAll, CommandKind.Action, async (_, _) => new SavedFiles(await SaveAllAsync()))
			.WithTitle("Save all")
			.WithCategory("File")
			.WithDescription("Writes every document with unsaved changes and returns the paths it wrote. Prefer file.save to write one document.");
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

	private Task<ChangedDocument> UndoAsync(DocumentArguments arguments)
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

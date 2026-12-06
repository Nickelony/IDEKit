using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// Creates the commands that let an agent or a script read what the user sees in the editor, move around the open
/// documents and propose a change.
/// </summary>
/// <remarks>
/// <para>
/// The commands are <c>editor.getContext</c> (a query), <c>editor.openDocument</c>, <c>editor.goTo</c>, <c>editor.select</c> and
/// <c>editor.revealLine</c>. The hooks of the host add the others:
/// <list type="bullet">
/// <item>
/// <description><c>editor.runCommand</c> with <see cref="EditorCommandHooks.TryRunCommandAsync"/></description>
/// </item>
/// <item>
/// <description><c>editor.getDiagnostics</c> with <see cref="EditorCommandHooks.GetDiagnosticsAsync"/></description>
/// </item>
/// <item>
/// <description>
/// <c>editor.getWorkspaceDiagnostics</c> with <see cref="EditorCommandHooks.GetWorkspaceDiagnosticsAsync"/>
/// </description>
/// </item>
/// <item>
/// <description>
/// <c>editor.getDocumentSymbols</c> with <see cref="EditorCommandHooks.GetDocumentSymbolProvider"/>
/// </description>
/// </item>
/// <item>
/// <description>
/// <c>editor.searchWorkspaceSymbols</c> with <see cref="EditorCommandHooks.GetWorkspaceSymbolProviders"/>
/// </description>
/// </item>
/// <item>
/// <description><c>editor.proposeChange</c> with <see cref="EditorCommandHooks.ReviewChangeAsync"/></description>
/// </item>
/// </list>
/// Every line and character an argument or an answer carries is zero-based and counts UTF-16 code units, and the end of a range is
/// exclusive, as in the language server protocol.
/// </para>
/// <para>
/// A command that names a position or a range refuses one outside the document with the bounds in its message, because an agent
/// that miscounts a line would otherwise act on the wrong text with no error. An edit of <c>editor.proposeChange</c> names its
/// target by a text that occurs once instead of by an offset, for the same reason. The handlers touch the editors, so the runner
/// that runs them needs a dispatcher of the thread that owns the editors.
/// </para>
/// </remarks>
public sealed class EditorCommandFactory
{
	private const string GetContext = "editor.getContext";
	private const string OpenDocument = "editor.openDocument";
	private const string GoTo = "editor.goTo";
	private const string Select = "editor.select";
	private const string RevealLine = "editor.revealLine";
	private const string RunCommand = "editor.runCommand";

	private readonly EditorContextService _context;
	private readonly EditorCommandHooks _hooks;
	private readonly EditorCommandOptions _options;
	private readonly EditorPathResolver _paths;
	private readonly TimeSpan _reviewNoticeInterval;

	private EditorCommandFactory(
		EditorContextService context,
		EditorCommandHooks hooks,
		DocumentIdentityPolicy identityPolicy,
		EditorCommandOptions options,
		TimeSpan reviewNoticeInterval
	)
	{
		_context = context;
		_hooks = hooks;
		_options = options;
		_paths = new EditorPathResolver(context, identityPolicy, options);
		_reviewNoticeInterval = reviewNoticeInterval;
	}

	/// <summary>
	/// How often <c>editor.proposeChange</c> repeats that it waits for the user, so a client that gives up on silence
	/// keeps waiting.
	/// </summary>
	internal static TimeSpan DefaultReviewNoticeInterval { get; } = TimeSpan.FromSeconds(10);

	/// <summary>Creates the editor commands.</summary>
	/// <param name="context">The service that captures the context the query command reads.</param>
	/// <param name="hooks">The host callbacks that reach the documents.</param>
	/// <param name="identityPolicy">
	/// The identity policy of the host, which decides whether a path lies inside a workspace root folder and which documents
	/// are one document.
	/// </param>
	/// <param name="options">
	/// The bounds of the commands, or <see langword="null"/> to use <see cref="EditorCommandOptions.Default"/>, which
	/// lists no workspace folder, so the commands serve no file until the host sets
	/// <see cref="EditorCommandOptions.WorkspaceRootFolderPaths"/>.
	/// </param>
	/// <returns>The descriptors to add to the catalog of the command runner.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="context"/>, <paramref name="hooks"/> or <paramref name="identityPolicy"/> is
	/// <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// A workspace root folder path is blank, relative or a duplicate, or the hooks name a symbol provider or review a change
	/// without <see cref="EditorCommandHooks.ReadTextAsync"/>.
	/// </exception>
	public static IReadOnlyList<CommandDescriptor> CreateCommands(
		EditorContextService context,
		EditorCommandHooks hooks,
		DocumentIdentityPolicy identityPolicy,
		EditorCommandOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(identityPolicy);

		return new EditorCommandFactory(
			context,
			hooks,
			identityPolicy,
			options: options ?? EditorCommandOptions.Default,
			reviewNoticeInterval: DefaultReviewNoticeInterval
		).Create();
	}

	/// <summary>
	/// Creates the editor commands with a notice interval of the review other than the default, which a test shortens.
	/// </summary>
	internal static IReadOnlyList<CommandDescriptor> CreateCommands(
		EditorContextService context,
		EditorCommandHooks hooks,
		DocumentIdentityPolicy identityPolicy,
		EditorCommandOptions? options,
		TimeSpan reviewNoticeInterval
	)
	{
		return new EditorCommandFactory(context, hooks, identityPolicy, options: options ?? EditorCommandOptions.Default, reviewNoticeInterval).Create();
	}

	private List<CommandDescriptor> Create()
	{
		if (_hooks.ReadTextAsync is null && (_hooks.GetDocumentSymbolProvider is not null || _hooks.ReviewChangeAsync is not null))
		{
			throw new ArgumentException(
				"A hook that names a symbol provider or reviews a change also needs ReadTextAsync, because both work on the text of a document.",
				"hooks"
			);
		}

		List<CommandDescriptor> commands =
		[
			CommandDescriptor
				.Create<EditorContextReading>(GetContext, CommandKind.Query, (_, cancellationToken) => ReadContextAsync(cancellationToken))
				.WithTitle("Read editor context")
				.WithCategory("Editor")
				.WithDescription(
					"Reads what the user sees: the active document with its language, caret, selection with its text and the lines on screen, and every open "
						+ "document with its unsaved state, version and diagnostics. Call it to learn what the user means by this or here. The version is the number "
						+ "the application gives the text of a document, absent when it numbers none, and the one that a diagnostics answer names. The answer is "
						+ "read-only, and a diagnostic can lag a recent edit by a moment. Lines and characters are zero-based, characters count UTF-16 code units, and "
						+ "the end of a range is exclusive."
				),

			CommandDescriptor
				.Create<OpenDocumentArguments, EditorLocationReading>(
					OpenDocument,
					CommandKind.Action,
					(arguments, _, cancellationToken) => OpenDocumentAsync(arguments, cancellationToken)
				)
				.WithTitle("Open document")
				.WithCategory("Editor")
				.WithDescription(
					"Shows a document in the editor and makes it the active one, opening it when it is not open. The answer is the position of its caret. "
						+ "It refuses a path outside the workspace folders."
				),

			CommandDescriptor
				.Create<GoToArguments, EditorLocationReading>(
					GoTo,
					CommandKind.Action,
					(arguments, _, cancellationToken) => GoToAsync(arguments, cancellationToken)
				)
				.WithTitle("Go to position")
				.WithCategory("Editor")
				.WithDescription(
					"Moves the caret of a document to a line and a character and scrolls the position into view, clearing the selection. The document opens and "
						+ "becomes the active one. Lines and characters are zero-based, and a position outside the document is an error."
				),

			CommandDescriptor
				.Create<SelectRangeArguments, EditorLocationReading>(
					Select,
					CommandKind.Action,
					(arguments, _, cancellationToken) => SelectAsync(arguments, cancellationToken)
				)
				.WithTitle("Select range")
				.WithCategory("Editor")
				.WithDescription(
					"Selects a range of a document with the caret at its end and scrolls it into view, so the user sees what you mean. Lines and characters "
						+ "are zero-based, the end is exclusive, and a range outside the document or one that ends before it starts is an error."
				),

			CommandDescriptor
				.Create<RevealLineArguments, EditorLocationReading>(
					RevealLine,
					CommandKind.Action,
					(arguments, _, cancellationToken) => RevealLineAsync(arguments, cancellationToken)
				)
				.WithTitle("Reveal line")
				.WithCategory("Editor")
				.WithDescription(
					"Scrolls a line of a document into view without moving the caret or the selection. Use go to position when the caret should move too. "
						+ "The line is zero-based, and a line outside the document is an error."
				),
		];

		if (_hooks.TryRunCommandAsync is { } runAsync)
		{
			commands.Add(
				CommandDescriptor
					.Create<RunEditorCommandArguments, RanEditorCommandReading>(
						RunCommand,
						CommandKind.Action,
						(arguments, _, cancellationToken) => RunCommandAsync(runAsync, arguments, cancellationToken)
					)
					.WithTitle("Run editor command")
					.WithCategory("Editor")
					.WithDescription(
						"Runs an editor command of the application by its id, such as the one that formats the document. The host decides which ids exist, and an "
							+ "unknown id is an error. Prefer a command of its own, such as editor.goTo, when one does the job."
					)
			);
		}

		commands.AddRange(new DiagnosticsCommandFactory(_paths, _hooks).Create());
		commands.AddRange(new SymbolCommandFactory(_paths, _hooks, _options).Create());
		commands.AddRange(new ProposeChangeCommandFactory(_paths, _hooks, _reviewNoticeInterval).Create());

		return commands;
	}

	private async Task<EditorContextReading> ReadContextAsync(CancellationToken cancellationToken)
	{
		EditorContextSnapshot snapshot = _paths.CaptureReachable();
		ActiveEditorContext? current = snapshot.Active;

		ActiveEditorReading? active = current is null
			? null
			: new ActiveEditorReading(
				Path: EditorPathResolver.PathOf(current.DocumentUri),
				Version: await GetVersionAsync(current.DocumentUri, cancellationToken).ConfigureAwait(true),
				LanguageId: current.LanguageId,
				IsDirty: current.IsDirty,
				LineCount: current.LineCount,
				CaretOffset: current.CaretOffset,
				Caret: current.Caret,
				SelectionOffset: current.Selection.Offset,
				SelectionLength: current.Selection.Length,
				Selection: current.SelectionPositionRange,
				SelectedText: current.SelectedText,
				SelectedTextTruncated: current.SelectedTextTruncated,
				FirstVisibleLineIndex: current.FirstVisibleLineIndex,
				LastVisibleLineIndex: current.LastVisibleLineIndex
			);

		List<OpenDocumentReading> open = [];

		foreach (OpenDocumentContext document in snapshot.OpenDocuments)
		{
			open.Add(
				new OpenDocumentReading(
					Path: EditorPathResolver.PathOf(document.DocumentUri),
					Version: await GetVersionAsync(document.DocumentUri, cancellationToken).ConfigureAwait(true),
					LanguageId: document.LanguageId,
					IsActive: document.IsActive,
					IsDirty: document.IsDirty,
					DiagnosticCount: document.DiagnosticCount,
					Diagnostics: document.Diagnostics
				)
			);
		}

		return new EditorContextReading(active, open);
	}

	private async Task<long?> GetVersionAsync(DocumentUri uri, CancellationToken cancellationToken) =>
		_hooks.GetDocumentVersionAsync is { } getVersionAsync ? await getVersionAsync(uri, cancellationToken).ConfigureAwait(true) : null;

	private async Task<EditorLocationReading> OpenDocumentAsync(OpenDocumentArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, CodeEditor target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var caret = new TextPosition(target.CaretLineNumber - 1, target.CaretColumnNumber - 1);

		return new EditorLocationReading(EditorPathResolver.PathOf(uri), new TextPositionRange(caret, caret));
	}

	private async Task<EditorLocationReading> GoToAsync(GoToArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, CodeEditor target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var position = new TextPosition(arguments.Line, arguments.Character);

		ValidatePosition(target, position, "the position");
		target.MoveCaret(position.Line + 1, position.Character + 1);

		return new EditorLocationReading(EditorPathResolver.PathOf(uri), new TextPositionRange(position, position));
	}

	private async Task<EditorLocationReading> SelectAsync(SelectRangeArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, CodeEditor target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var start = new TextPosition(arguments.StartLine, arguments.StartCharacter);
		var end = new TextPosition(arguments.EndLine, arguments.EndCharacter);

		ValidatePosition(target, start, "the start of the range");
		ValidatePosition(target, end, "the end of the range");

		if (end < start)
			throw new CommandInvalidArgumentsException("The range ends before it starts. Pass the start first.");

		var range = new TextPositionRange(start, end);

		target.SelectRange(range);

		return new EditorLocationReading(EditorPathResolver.PathOf(uri), range);
	}

	private async Task<EditorLocationReading> RevealLineAsync(RevealLineArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, CodeEditor target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var position = new TextPosition(arguments.Line, 0);

		ValidatePosition(target, position, "the line");
		target.RevealLine(position.Line + 1);

		return new EditorLocationReading(EditorPathResolver.PathOf(uri), new TextPositionRange(position, position));
	}

	private static async Task<RanEditorCommandReading> RunCommandAsync(
		Func<string, CancellationToken, Task<bool>> runAsync,
		RunEditorCommandArguments arguments,
		CancellationToken cancellationToken
	)
	{
		if (string.IsNullOrWhiteSpace(arguments.Id))
			throw new CommandInvalidArgumentsException("The id of the editor command must not be empty.");

		if (!await runAsync(arguments.Id, cancellationToken).ConfigureAwait(true))
			throw new CommandInvalidArgumentsException($"The editor command '{arguments.Id}' does not exist or may not be run.");

		return new RanEditorCommandReading(arguments.Id);
	}

	private async Task<(DocumentUri Uri, CodeEditor Target)> RequireTargetAsync(string? path, CancellationToken cancellationToken)
	{
		DocumentUri uri = _paths.ResolveUri(path);

		CodeEditor? target = await _hooks.OpenDocumentAsync(uri, cancellationToken).ConfigureAwait(true);

		return (uri, target ?? throw new CommandUnavailableException($"{EditorPathResolver.PathOf(uri)} cannot be shown."));
	}

	private static void ValidatePosition(CodeEditor target, TextPosition position, string what)
	{
		if (position.Line < 0 || position.Line >= target.LineCount)
		{
			throw new CommandInvalidArgumentsException(
				$"The line of {what} is {position.Line}, but the document has lines 0 to {target.LineCount - 1}."
			);
		}

		int length = target.GetLineLength(position.Line + 1);

		if (position.Character < 0 || position.Character > length)
		{
			throw new CommandInvalidArgumentsException(
				$"The character of {what} is {position.Character}, but line {position.Line} has characters 0 to {length}."
			);
		}
	}
}

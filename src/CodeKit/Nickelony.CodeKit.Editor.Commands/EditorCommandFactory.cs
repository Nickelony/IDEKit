using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Creates the commands that let an agent or a script read what the person sees in the editor and move around the open documents.</summary>
/// <remarks>
/// <para>
/// The commands are <c>editor.getContext</c> (a query), <c>editor.openDocument</c>, <c>editor.goTo</c>, <c>editor.select</c>,
/// <c>editor.revealLine</c> and, when the host gives <see cref="EditorCommandHooks.RunEditorCommandAsync"/>, <c>editor.runCommand</c>.
/// Every line and character an argument or an answer carries is zero-based and counts UTF-16 code units, and the end of a range is exclusive,
/// as in the language server protocol.
/// </para>
/// <para>
/// A command that names a position or a range refuses one outside the document with the bounds in its message, because an agent that miscounts a line
/// would otherwise act on the wrong text with no error. The handlers touch the editors, so the runner that runs them needs a dispatcher of the thread
/// that owns the editors.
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
	private readonly IReadOnlyList<string>? _roots;
	private readonly LocalPathComparisonPolicy _comparison = LocalPathComparisonPolicy.ForCurrentPlatform;

	private EditorCommandFactory(EditorContextService context, EditorCommandHooks hooks, EditorCommandOptions options)
	{
		_context = context;
		_hooks = hooks;

		_roots = options.WorkspaceRoots is { } roots ? LocalPath.NormalizeRoots(roots, new DocumentIdentityPolicy { FileDefault = _comparison }) : null;
	}

	/// <summary>Creates the editor commands.</summary>
	/// <param name="context">The service that captures the context the query command reads.</param>
	/// <param name="hooks">The host callbacks that reach the documents.</param>
	/// <param name="options">The bounds of the commands, or <see langword="null"/> to use <see cref="EditorCommandOptions.Default"/>.</param>
	/// <returns>The descriptors to add to the catalog of the command runner.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="hooks"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A workspace root is blank, relative or a duplicate.</exception>
	public static IReadOnlyList<CommandDescriptor> CreateCommands(EditorContextService context, EditorCommandHooks hooks, EditorCommandOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(hooks);

		return new EditorCommandFactory(context, hooks, options ?? EditorCommandOptions.Default).Create();
	}

	private List<CommandDescriptor> Create()
	{
		List<CommandDescriptor> commands =
		[
			CommandDescriptor
				.Create<EditorContextReading>(GetContext, CommandKind.Query, (_, _) => Task.FromResult(ReadContext()))
				.WithTitle("Read editor context")
				.WithCategory("Editor")
				.WithDescription(
					"Reads what the person sees: the active document with its language, caret, selection with its text and the lines on screen, and every open "
						+ "document with its unsaved state and diagnostics. Call it to learn what the person means by this or here. The answer is read-only, and a "
						+ "diagnostic can lag a recent edit by a moment. Lines and characters are zero-based, characters count UTF-16 code units, and the end of a "
						+ "range is exclusive."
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
					"Selects a range of a document with the caret at its end and scrolls it into view, so the person sees what you mean. Lines and characters "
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

		if (_hooks.RunEditorCommandAsync is { } run)
		{
			commands.Add(
				CommandDescriptor
					.Create<RunEditorCommandArguments, RanEditorCommandReading>(
						RunCommand,
						CommandKind.Action,
						(arguments, _, cancellationToken) => RunEditorCommandAsync(run, arguments, cancellationToken)
					)
					.WithTitle("Run editor command")
					.WithCategory("Editor")
					.WithDescription(
						"Runs an editor command of the application by its id, such as the one that formats the document. The host decides which ids exist, and an "
							+ "unknown id is an error. Prefer a command of its own, such as editor.goTo, when one does the job."
					)
			);
		}

		return commands;
	}

	private EditorContextReading ReadContext()
	{
		EditorContextSnapshot snapshot = _context.Capture();
		ActiveEditorContext? current = snapshot.Active;

		ActiveEditorReading? active = current is null
			? null
			: new ActiveEditorReading(
				Path: PathOf(current.DocumentUri),
				Language: current.LanguageId,
				IsDirty: current.IsDirty,
				LineCount: current.LineCount,
				CaretOffset: current.CaretOffset,
				Caret: current.Caret,
				SelectionOffset: current.Selection.Offset,
				SelectionLength: current.Selection.Length,
				Selection: current.SelectionRange,
				SelectedText: current.SelectedText,
				SelectedTextTruncated: current.SelectedTextTruncated,
				FirstVisibleLine: current.FirstVisibleLine,
				LastVisibleLine: current.LastVisibleLine
			);

		List<OpenDocumentReading> open = [];

		foreach (OpenDocumentContext document in snapshot.OpenDocuments)
		{
			open.Add(
				new OpenDocumentReading(
					Path: PathOf(document.DocumentUri),
					Language: document.LanguageId,
					IsActive: document.IsActive,
					IsDirty: document.IsDirty,
					DiagnosticCount: document.DiagnosticCount,
					Diagnostics: document.Diagnostics
				)
			);
		}

		return new EditorContextReading(active, open);
	}

	private async Task<EditorLocationReading> OpenDocumentAsync(OpenDocumentArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, IEditorNavigationTarget target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var caret = new TextPosition(target.CaretLineNumber - 1, target.CaretColumn - 1);

		return new EditorLocationReading(PathOf(uri), new TextPositionRange(caret, caret));
	}

	private async Task<EditorLocationReading> GoToAsync(GoToArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, IEditorNavigationTarget target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var position = new TextPosition(arguments.Line, arguments.Character);

		RequirePosition(target, position, "the position");
		target.MoveCaret(position.Line + 1, position.Character + 1);

		return new EditorLocationReading(PathOf(uri), new TextPositionRange(position, position));
	}

	private async Task<EditorLocationReading> SelectAsync(SelectRangeArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, IEditorNavigationTarget target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var start = new TextPosition(arguments.StartLine, arguments.StartCharacter);
		var end = new TextPosition(arguments.EndLine, arguments.EndCharacter);

		RequirePosition(target, start, "the start of the range");
		RequirePosition(target, end, "the end of the range");

		if (end < start)
			throw new CommandInvalidArgumentsException("The range ends before it starts. Pass the start first.");

		var range = new TextPositionRange(start, end);

		target.SelectRange(range);

		return new EditorLocationReading(PathOf(uri), range);
	}

	private async Task<EditorLocationReading> RevealLineAsync(RevealLineArguments arguments, CancellationToken cancellationToken)
	{
		(DocumentUri uri, IEditorNavigationTarget target) = await RequireTargetAsync(arguments.Path, cancellationToken).ConfigureAwait(true);

		var position = new TextPosition(arguments.Line, 0);

		RequirePosition(target, position, "the line");
		target.RevealLine(position.Line + 1);

		return new EditorLocationReading(PathOf(uri), new TextPositionRange(position, position));
	}

	private static async Task<RanEditorCommandReading> RunEditorCommandAsync(
		Func<string, CancellationToken, Task<bool>> run,
		RunEditorCommandArguments arguments,
		CancellationToken cancellationToken
	)
	{
		if (string.IsNullOrWhiteSpace(arguments.Id))
			throw new CommandInvalidArgumentsException("The id of the editor command must not be empty.");

		if (!await run(arguments.Id, cancellationToken).ConfigureAwait(true))
			throw new CommandInvalidArgumentsException($"No editor command has the id '{arguments.Id}'.");

		return new RanEditorCommandReading(arguments.Id);
	}

	private async Task<(DocumentUri Uri, IEditorNavigationTarget Target)> RequireTargetAsync(string? path, CancellationToken cancellationToken)
	{
		DocumentUri uri = ResolveUri(path);

		IEditorNavigationTarget? target = await _hooks.OpenDocumentAsync(uri, cancellationToken).ConfigureAwait(true);

		return (uri, target ?? throw new CommandUnavailableException($"{PathOf(uri)} cannot be shown."));
	}

	// No path means the active document. A path is a URI or a local path, and a relative path starts at the first workspace folder, because the
	// working folder of the process means nothing to a caller.
	private DocumentUri ResolveUri(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			return _context.Capture().Active?.DocumentUri ?? throw new CommandUnavailableException("Open a document first.");

		DocumentUri uri = DocumentUri.TryParse(path, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? parsed) ? parsed : FromPath(path);

		if (_roots is not null && uri.IsFile && !_roots.Any(root => LocalPath.IsDirectoryOrDescendant(uri.LocalPath, root, _comparison)))
			throw new CommandInvalidArgumentsException($"{uri.LocalPath} is outside the workspace folders. Pass a path inside {string.Join(", ", _roots)}.");

		return uri;
	}

	private DocumentUri FromPath(string path)
	{
		try
		{
			if (Path.IsPathFullyQualified(path))
				return DocumentUri.FromLocalPath(path);

			if (_roots is not { Count: > 0 })
				throw new CommandInvalidArgumentsException($"{path} is not a full path. Pass the full path.");

			return DocumentUri.FromLocalPath(Path.GetFullPath(path, _roots[0]));
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
		{
			throw new CommandInvalidArgumentsException($"{path} is not a valid path.", exception);
		}
	}

	private static void RequirePosition(IEditorNavigationTarget target, TextPosition position, string what)
	{
		if (position.Line < 0 || position.Line >= target.LineCount)
			throw new CommandInvalidArgumentsException($"The line of {what} is {position.Line}, but the document has lines 0 to {target.LineCount - 1}.");

		int length = target.GetLineLength(position.Line + 1);

		if (position.Character < 0 || position.Character > length)
			throw new CommandInvalidArgumentsException($"The character of {what} is {position.Character}, but line {position.Line} has characters 0 to {length}.");
	}

	private static string PathOf(DocumentUri uri) => uri.LocalPath ?? uri.ToString();
}

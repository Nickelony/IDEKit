using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Describes what the language server of one connection session advertised during initialization and, when
/// <see cref="LanguageServerClientOptions.HonorDynamicRegistration"/> is set, registered since, as one immutable snapshot.
/// </summary>
/// <remarks>
/// <para>
/// A reader gets every member from one session: the flags, the text-synchronization mode, and the semantic-token legend
/// never mix two connection generations, because <see cref="ILanguageServerClient.NegotiatedCapabilities"/> hands
/// out the whole snapshot at once.
/// </para>
/// <para>
/// <see cref="None"/> is the snapshot of a client with no negotiated session, before initialization completes
/// and after the connection is detached or becomes unavailable. A capability the server did not advertise reads
/// <see langword="false"/> like one that is not negotiated yet.
/// </para>
/// <para>
/// Equality compares every member by content, and the legend, trigger-character and command
/// lists element by element in order, so a reader that captured a snapshot compares it with a later read to learn
/// whether the negotiated state changed.
/// </para>
/// </remarks>
public sealed record NegotiatedServerCapabilities
{
	/// <summary>
	/// The snapshot of a client with no negotiated session: every flag is <see langword="false"/>,
	/// <see cref="SupportsDidOpenClose"/> is <see langword="null"/>, the legend is empty, and the name and the version
	/// of the server are <see langword="null"/>.
	/// </summary>
	public static NegotiatedServerCapabilities None { get; } = new();

	/// <summary>The name that the server stated about itself in the initialize answer, or <see langword="null"/>.</summary>
	/// <remarks>
	/// The name comes from the optional <c>serverInfo</c> member, so it is <see langword="null"/> when the server
	/// omitted it, stated it as anything but text, or no session is negotiated (<see cref="None"/>). A registration
	/// does not change it. A host shows it, for example in a log or a status line, and never decides on it.
	/// </remarks>
	public string? ServerName { get; init; }

	/// <summary>The version that the server stated about itself in the initialize answer, or <see langword="null"/>.</summary>
	/// <remarks>
	/// The version comes from the optional <c>serverInfo</c> member, and it is <see langword="null"/> in the cases that
	/// leave <see cref="ServerName"/> <see langword="null"/>, and for a server that states a name without a version.
	/// </remarks>
	public string? ServerVersion { get; init; }

	/// <summary>The text-document synchronization mode the server negotiated.</summary>
	/// <remarks>
	/// A server that advertises no text synchronization also reads <see cref="TextDocumentSyncKind.None"/>,
	/// which startup accepts only when <see cref="LanguageServerClientOptions.RequireTextDocumentSynchronization"/>
	/// is <see langword="false"/>.
	/// </remarks>
	public TextDocumentSyncKind TextDocumentSyncKind { get; init; }

	/// <summary>
	/// Whether the server asked for <c>textDocument/didOpen</c> and <c>textDocument/didClose</c>,
	/// or <see langword="null"/> when nothing states it.
	/// </summary>
	/// <remarks>
	/// <see langword="false"/> means the server asked for neither, so the Provider sends neither and answers requests
	/// for the document by its URI. A server that advertises no <c>textDocumentSync</c> reads <see langword="false"/>,
	/// because the specification's default is <see cref="TextDocumentSyncKind.None"/>. Only a snapshot
	/// that states nothing reads <see langword="null"/>, such as <see cref="None"/>, and the Provider sends
	/// both notifications then. The change notification follows <see cref="TextDocumentSyncKind"/> alone.
	/// </remarks>
	public bool? SupportsDidOpenClose { get; init; }

	/// <summary>
	/// Whether the server asked for <c>textDocument/didSave</c> notifications through the <c>save</c> option
	/// of <c>textDocumentSync</c>.
	/// </summary>
	/// <remarks>
	/// A <c>textDocumentSync</c> that is the number of a kind other than <see cref="TextDocumentSyncKind.None"/> asks
	/// for them without the text.
	/// </remarks>
	public bool SupportsDidSave { get; init; }

	/// <summary>
	/// Whether the server wants a <c>textDocument/willSave</c> notification before a document is written.
	/// </summary>
	public bool SupportsWillSave { get; init; }

	/// <summary>
	/// Whether the server answers <c>textDocument/willSaveWaitUntil</c> with the edits to apply before a document
	/// is written.
	/// </summary>
	public bool SupportsWillSaveWaitUntil { get; init; }

	/// <summary>Whether the server asked for the saved text in the <c>textDocument/didSave</c> notification.</summary>
	/// <remarks>
	/// It is <see langword="false"/> whenever <see cref="SupportsDidSave"/> is.
	/// </remarks>
	public bool DidSaveIncludesText { get; init; }

	/// <summary>The semantic token types of the server's legend.</summary>
	public IReadOnlyList<string> SemanticTokenTypes { get; init; } = [];

	/// <summary>The semantic token modifiers of the server's legend.</summary>
	public IReadOnlyList<string> SemanticTokenModifiers { get; init; } = [];

	/// <summary>Whether the server supports <c>textDocument/completion</c>.</summary>
	public bool SupportsCompletion { get; init; }

	/// <summary>Whether the server supports <c>completionItem/resolve</c>.</summary>
	public bool SupportsCompletionResolve { get; init; }

	/// <summary>The characters that the server opens completion on when they are typed.</summary>
	public IReadOnlyList<string> CompletionTriggerCharacters { get; init; } = [];

	/// <summary>Whether the server supports <c>textDocument/documentSymbol</c>.</summary>
	public bool SupportsDocumentSymbols { get; init; }

	/// <summary>Whether the server supports <c>workspace/symbol</c>.</summary>
	public bool SupportsWorkspaceSymbols { get; init; }

	/// <summary>Whether the server supports <c>workspaceSymbol/resolve</c>.</summary>
	/// <remarks>
	/// A server that advertises the request may list a symbol without its range and answer the range when asked,
	/// so a host resolves the symbol that the user chose.
	/// </remarks>
	public bool SupportsWorkspaceSymbolResolve { get; init; }

	/// <summary>Whether the server supports <c>textDocument/codeAction</c>.</summary>
	public bool SupportsCodeActions { get; init; }

	/// <summary>Whether the server supports <c>codeAction/resolve</c>.</summary>
	/// <remarks>
	/// The resolve flow is host-owned because it sends an action payload back over the connection.
	/// </remarks>
	public bool SupportsCodeActionResolve { get; init; }

	/// <summary>The code-action kinds the server may return, or an empty list when it names none.</summary>
	/// <remarks>
	/// An empty list does not mean that the server returns no action: a server that names no kinds may return any kind.
	/// </remarks>
	public IReadOnlyList<string> CodeActionKinds { get; init; } = [];

	/// <summary>
	/// The commands the server executes through <c>workspace/executeCommand</c>, or an empty list
	/// when it advertises none.
	/// </summary>
	/// <remarks>
	/// A command that the server does not list here is not a server command: the server may name it in a code action
	/// for the client to interpret, as the Roslyn language server does for its <c>roslyn.client.*</c> commands.
	/// </remarks>
	public IReadOnlyList<string> ExecuteCommandNames { get; init; } = [];

	/// <summary>Whether the server supports <c>textDocument/references</c>.</summary>
	public bool SupportsReferences { get; init; }

	/// <summary>Whether the server supports <c>textDocument/documentHighlight</c>.</summary>
	public bool SupportsDocumentHighlights { get; init; }

	/// <summary>Whether the server supports <c>textDocument/selectionRange</c>.</summary>
	public bool SupportsSelectionRanges { get; init; }

	/// <summary>Whether the server supports <c>textDocument/documentLink</c>.</summary>
	public bool SupportsDocumentLinks { get; init; }

	/// <summary>Whether the server supports <c>documentLink/resolve</c>.</summary>
	/// <remarks>
	/// A server that advertises the request may list a link without its target and answer the target when asked,
	/// so a host resolves the link that the user chose.
	/// </remarks>
	public bool SupportsDocumentLinkResolve { get; init; }

	/// <summary>Whether the server supports <c>textDocument/inlayHint</c>.</summary>
	public bool SupportsInlayHints { get; init; }

	/// <summary>Whether the server supports <c>inlayHint/resolve</c>.</summary>
	/// <remarks>
	/// A server that advertises the request may list a hint without its tooltip and answer it when asked, so a host
	/// resolves the hint that the user points at.
	/// </remarks>
	public bool SupportsInlayHintResolve { get; init; }

	/// <summary>Whether the server supports <c>textDocument/inlineCompletion</c>.</summary>
	public bool SupportsInlineCompletions { get; init; }

	/// <summary>Whether the server supports <c>textDocument/codeLens</c>.</summary>
	public bool SupportsCodeLenses { get; init; }

	/// <summary>Whether the server supports <c>codeLens/resolve</c>.</summary>
	/// <remarks>
	/// A server that advertises the request may list a lens without its command and answer the command when asked,
	/// so a host resolves the lenses it shows.
	/// </remarks>
	public bool SupportsCodeLensResolve { get; init; }

	/// <summary>
	/// Whether the server supports <c>textDocument/documentColor</c> and <c>textDocument/colorPresentation</c>.
	/// </summary>
	public bool SupportsDocumentColors { get; init; }

	/// <summary>Whether the server supports <c>textDocument/linkedEditingRange</c>.</summary>
	public bool SupportsLinkedEditing { get; init; }

	/// <summary>Whether the server supports <c>textDocument/inlineValue</c>.</summary>
	public bool SupportsInlineValues { get; init; }

	/// <summary>Whether the server supports <c>textDocument/rename</c>.</summary>
	public bool SupportsRename { get; init; }

	/// <summary>Whether the server supports <c>textDocument/prepareRename</c>.</summary>
	/// <remarks>
	/// It is <see langword="false"/> whenever <see cref="SupportsRename"/> is, because only the object form
	/// of the <c>renameProvider</c> capability can advertise it.
	/// </remarks>
	public bool SupportsPrepareRename { get; init; }

	/// <summary>Whether the server supports <c>textDocument/formatting</c>.</summary>
	public bool SupportsFormatting { get; init; }

	/// <summary>Whether the server supports <c>textDocument/rangeFormatting</c>.</summary>
	public bool SupportsRangeFormatting { get; init; }

	/// <summary>Whether the server supports <c>textDocument/onTypeFormatting</c>.</summary>
	public bool SupportsOnTypeFormatting { get; init; }

	/// <summary>
	/// The characters that trigger <c>textDocument/onTypeFormatting</c> when they are typed, or an empty list
	/// when the server names none.
	/// </summary>
	public IReadOnlyList<string> OnTypeFormattingTriggerCharacters { get; init; } = [];

	/// <summary>Whether the server supports <c>textDocument/hover</c>.</summary>
	public bool SupportsHover { get; init; }

	/// <summary>Whether the server supports <c>textDocument/definition</c>.</summary>
	public bool SupportsDefinition { get; init; }

	/// <summary>
	/// Whether the server supports <c>textDocument/prepareCallHierarchy</c> and the requests that expand its items.
	/// </summary>
	public bool SupportsCallHierarchy { get; init; }

	/// <summary>
	/// Whether the server supports <c>textDocument/prepareTypeHierarchy</c> and the requests that expand its items.
	/// </summary>
	public bool SupportsTypeHierarchy { get; init; }

	/// <summary>Whether the server supports <c>textDocument/typeDefinition</c>.</summary>
	public bool SupportsTypeDefinition { get; init; }

	/// <summary>Whether the server supports <c>textDocument/declaration</c>.</summary>
	public bool SupportsDeclaration { get; init; }

	/// <summary>Whether the server supports <c>textDocument/implementation</c>.</summary>
	public bool SupportsImplementation { get; init; }

	/// <summary>Whether the server supports <c>textDocument/signatureHelp</c>.</summary>
	public bool SupportsSignatureHelp { get; init; }

	/// <summary>The characters that the server opens signature help on when they are typed.</summary>
	public IReadOnlyList<string> SignatureHelpTriggerCharacters { get; init; } = [];

	/// <summary>The characters that the server updates signature help on when it is already open.</summary>
	public IReadOnlyList<string> SignatureHelpRetriggerCharacters { get; init; } = [];

	/// <summary>Whether the server supports <c>textDocument/foldingRange</c>.</summary>
	public bool SupportsFoldingRanges { get; init; }

	/// <summary>Whether the server supports full semantic token requests.</summary>
	public bool SupportsSemanticTokensFull { get; init; }

	/// <summary>
	/// Whether the server answers <c>textDocument/semanticTokens/full/delta</c> with edits to a previous token set.
	/// </summary>
	/// <remarks>
	/// It is <see langword="false"/> whenever <see cref="SupportsSemanticTokensFull"/> is.
	/// </remarks>
	public bool SupportsSemanticTokensDelta { get; init; }

	/// <summary>
	/// Whether the server answers <c>textDocument/semanticTokens/range</c> with the tokens of one range.
	/// </summary>
	public bool SupportsSemanticTokensRange { get; init; }

	/// <summary>Whether the server supports pull diagnostics (<c>textDocument/diagnostic</c>).</summary>
	public bool SupportsPullDiagnostics { get; init; }

	/// <summary>
	/// Whether the server answers <c>workspace/diagnostic</c> with the diagnostics of the documents
	/// of the whole workspace.
	/// </summary>
	public bool SupportsWorkspaceDiagnostics { get; init; }

	/// <summary>
	/// Whether the server wants <c>workspace/didChangeWorkspaceFolders</c> when a folder joins or leaves the workspace.
	/// </summary>
	public bool SupportsWorkspaceFolderChanges { get; init; }

	/// <summary>The file operations the server wants to hear about, each under its filters.</summary>
	public NegotiatedFileOperationCapabilities FileOperations { get; init; } = NegotiatedFileOperationCapabilities.None;

	/// <summary>
	/// The diagnostic sources a pull request asks for, by identifier, in the order the server stated
	/// or registered them.
	/// </summary>
	/// <remarks>
	/// A <see langword="null"/> entry
	/// names the source that states no identifier, which a request asks for by sending no identifier. The list is empty
	/// exactly when <see cref="SupportsPullDiagnostics"/> is <see langword="false"/>, and it holds more than one entry
	/// when the server registered several sources, as one for a document's own diagnostics and one for its project's.
	/// </remarks>
	public IReadOnlyList<string?> PullDiagnosticIdentifiers { get; init; } = [];

	/// <summary>
	/// The watchers the server registered for <c>workspace/didChangeWatchedFiles</c> on the current connection,
	/// in registration order.
	/// </summary>
	/// <remarks>
	/// The list is empty for a server that registered none, and the provider then forwards every change it watches.
	/// It is never filled while <see cref="LanguageServerClientOptions.HonorDynamicRegistration"/>
	/// is <see langword="false"/>.
	/// </remarks>
	public IReadOnlyList<FileSystemWatcherPayload> FileWatchers { get; init; } = [];

	/// <summary>Determines whether the other snapshot holds the same negotiated state.</summary>
	/// <param name="other">The snapshot to compare with.</param>
	/// <returns>
	/// <see langword="true"/> when every flag and the synchronization mode are equal and each list holds equal strings
	/// in the same order; otherwise, <see langword="false"/>.
	/// </returns>
	public bool Equals(NegotiatedServerCapabilities? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		return string.Equals(ServerName, other.ServerName, StringComparison.Ordinal)
			&& string.Equals(ServerVersion, other.ServerVersion, StringComparison.Ordinal)
			&& TextDocumentSyncKind == other.TextDocumentSyncKind
			&& SupportsDidOpenClose == other.SupportsDidOpenClose
			&& SupportsDidSave == other.SupportsDidSave
			&& SupportsWillSave == other.SupportsWillSave
			&& SupportsWillSaveWaitUntil == other.SupportsWillSaveWaitUntil
			&& DidSaveIncludesText == other.DidSaveIncludesText
			&& SemanticTokenTypes.SequenceEqual(other.SemanticTokenTypes)
			&& SemanticTokenModifiers.SequenceEqual(other.SemanticTokenModifiers)
			&& SupportsCompletion == other.SupportsCompletion
			&& SupportsCompletionResolve == other.SupportsCompletionResolve
			&& CompletionTriggerCharacters.SequenceEqual(other.CompletionTriggerCharacters)
			&& SupportsDocumentSymbols == other.SupportsDocumentSymbols
			&& SupportsWorkspaceSymbols == other.SupportsWorkspaceSymbols
			&& SupportsWorkspaceSymbolResolve == other.SupportsWorkspaceSymbolResolve
			&& SupportsCodeActions == other.SupportsCodeActions
			&& SupportsCodeActionResolve == other.SupportsCodeActionResolve
			&& CodeActionKinds.SequenceEqual(other.CodeActionKinds)
			&& ExecuteCommandNames.SequenceEqual(other.ExecuteCommandNames)
			&& SupportsReferences == other.SupportsReferences
			&& SupportsDocumentHighlights == other.SupportsDocumentHighlights
			&& SupportsSelectionRanges == other.SupportsSelectionRanges
			&& SupportsDocumentLinks == other.SupportsDocumentLinks
			&& SupportsDocumentLinkResolve == other.SupportsDocumentLinkResolve
			&& SupportsInlayHints == other.SupportsInlayHints
			&& SupportsInlayHintResolve == other.SupportsInlayHintResolve
			&& SupportsInlineCompletions == other.SupportsInlineCompletions
			&& SupportsCodeLenses == other.SupportsCodeLenses
			&& SupportsCodeLensResolve == other.SupportsCodeLensResolve
			&& SupportsDocumentColors == other.SupportsDocumentColors
			&& SupportsLinkedEditing == other.SupportsLinkedEditing
			&& SupportsInlineValues == other.SupportsInlineValues
			&& SupportsRename == other.SupportsRename
			&& SupportsPrepareRename == other.SupportsPrepareRename
			&& SupportsFormatting == other.SupportsFormatting
			&& SupportsRangeFormatting == other.SupportsRangeFormatting
			&& SupportsOnTypeFormatting == other.SupportsOnTypeFormatting
			&& OnTypeFormattingTriggerCharacters.SequenceEqual(other.OnTypeFormattingTriggerCharacters)
			&& SupportsHover == other.SupportsHover
			&& SupportsDefinition == other.SupportsDefinition
			&& SupportsCallHierarchy == other.SupportsCallHierarchy
			&& SupportsTypeHierarchy == other.SupportsTypeHierarchy
			&& SupportsTypeDefinition == other.SupportsTypeDefinition
			&& SupportsDeclaration == other.SupportsDeclaration
			&& SupportsImplementation == other.SupportsImplementation
			&& SupportsSignatureHelp == other.SupportsSignatureHelp
			&& SignatureHelpTriggerCharacters.SequenceEqual(other.SignatureHelpTriggerCharacters)
			&& SignatureHelpRetriggerCharacters.SequenceEqual(other.SignatureHelpRetriggerCharacters)
			&& SupportsFoldingRanges == other.SupportsFoldingRanges
			&& SupportsSemanticTokensFull == other.SupportsSemanticTokensFull
			&& SupportsSemanticTokensDelta == other.SupportsSemanticTokensDelta
			&& SupportsSemanticTokensRange == other.SupportsSemanticTokensRange
			&& SupportsPullDiagnostics == other.SupportsPullDiagnostics
			&& SupportsWorkspaceDiagnostics == other.SupportsWorkspaceDiagnostics
			&& SupportsWorkspaceFolderChanges == other.SupportsWorkspaceFolderChanges
			&& FileOperations.Equals(other.FileOperations)
			&& PullDiagnosticIdentifiers.SequenceEqual(other.PullDiagnosticIdentifiers)
			&& FileWatchers.SequenceEqual(other.FileWatchers);
	}

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = new HashCode();

		hash.Add(ServerName, StringComparer.Ordinal);
		hash.Add(ServerVersion, StringComparer.Ordinal);
		hash.Add(TextDocumentSyncKind);
		hash.Add(SupportsDidOpenClose);
		hash.Add(SupportsDidSave);
		hash.Add(SupportsWillSave);
		hash.Add(SupportsWillSaveWaitUntil);
		hash.Add(DidSaveIncludesText);

		AddItems(ref hash, SemanticTokenTypes);
		AddItems(ref hash, SemanticTokenModifiers);

		hash.Add(SupportsCompletion);
		hash.Add(SupportsCompletionResolve);

		AddItems(ref hash, CompletionTriggerCharacters);

		hash.Add(SupportsDocumentSymbols);
		hash.Add(SupportsWorkspaceSymbols);
		hash.Add(SupportsWorkspaceSymbolResolve);
		hash.Add(SupportsCodeActions);
		hash.Add(SupportsCodeActionResolve);

		AddItems(ref hash, CodeActionKinds);

		AddItems(ref hash, ExecuteCommandNames);

		hash.Add(SupportsReferences);
		hash.Add(SupportsDocumentHighlights);
		hash.Add(SupportsSelectionRanges);
		hash.Add(SupportsDocumentLinks);
		hash.Add(SupportsDocumentLinkResolve);
		hash.Add(SupportsInlayHints);
		hash.Add(SupportsInlayHintResolve);
		hash.Add(SupportsInlineCompletions);
		hash.Add(SupportsCodeLenses);
		hash.Add(SupportsCodeLensResolve);
		hash.Add(SupportsDocumentColors);
		hash.Add(SupportsLinkedEditing);
		hash.Add(SupportsInlineValues);
		hash.Add(SupportsRename);
		hash.Add(SupportsPrepareRename);
		hash.Add(SupportsFormatting);
		hash.Add(SupportsRangeFormatting);
		hash.Add(SupportsOnTypeFormatting);

		AddItems(ref hash, OnTypeFormattingTriggerCharacters);

		hash.Add(SupportsHover);
		hash.Add(SupportsDefinition);
		hash.Add(SupportsCallHierarchy);
		hash.Add(SupportsTypeHierarchy);
		hash.Add(SupportsTypeDefinition);
		hash.Add(SupportsDeclaration);
		hash.Add(SupportsImplementation);
		hash.Add(SupportsSignatureHelp);

		AddItems(ref hash, SignatureHelpTriggerCharacters);
		AddItems(ref hash, SignatureHelpRetriggerCharacters);

		hash.Add(SupportsFoldingRanges);
		hash.Add(SupportsSemanticTokensFull);
		hash.Add(SupportsSemanticTokensDelta);
		hash.Add(SupportsSemanticTokensRange);
		hash.Add(SupportsPullDiagnostics);
		hash.Add(SupportsWorkspaceDiagnostics);
		hash.Add(SupportsWorkspaceFolderChanges);
		hash.Add(FileOperations);

		hash.Add(PullDiagnosticIdentifiers.Count);

		foreach (string? identifier in PullDiagnosticIdentifiers)
			hash.Add(identifier);

		hash.Add(FileWatchers.Count);

		foreach (FileSystemWatcherPayload watcher in FileWatchers)
			hash.Add(watcher);

		return hash.ToHashCode();
	}

	// The count goes in first so that the boundary between two lists changes the code.
	private static void AddItems(ref HashCode hash, IReadOnlyList<string> items)
	{
		hash.Add(items.Count);

		foreach (string item in items)
			hash.Add(item);
	}
}

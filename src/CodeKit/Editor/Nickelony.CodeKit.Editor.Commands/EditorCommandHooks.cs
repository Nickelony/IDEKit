using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// The host callbacks that the editor commands call to reach a document, to read what the host knows of it and to show
/// a change.
/// </summary>
/// <remarks>
/// Only <see cref="OpenDocumentAsync"/> is required. Each other hook adds the command that needs it, and the factory
/// leaves the command out when the host gives none, so a host offers what its editor can answer. Every hook runs
/// on the thread of the editors. A hook that takes a document runs only for a file inside
/// <see cref="EditorCommandOptions.WorkspaceRootFolderPaths"/> or a document of a scheme that
/// <see cref="EditorCommandOptions.AdditionalDocumentSchemes"/> lists, and the commands drop the answers of
/// <see cref="GetWorkspaceDiagnosticsAsync"/> and <see cref="GetWorkspaceSymbolProviders"/> outside them.
/// <see cref="TryRunCommandAsync"/> takes an id and no document, so the folders do not bound the editor that the
/// host's command acts on.
/// </remarks>
public sealed class EditorCommandHooks
{
	/// <summary>
	/// Shows a document and returns the editor that shows it, or <see langword="null"/> when the host
	/// cannot or will not show it.
	/// </summary>
	/// <remarks>
	/// The callback opens the document when no editor shows it and makes it the active one.
	/// </remarks>
	public required Func<DocumentUri, CancellationToken, Task<CodeEditor?>> OpenDocumentAsync { get; init; }

	/// <summary>
	/// Runs the editor command with an id and returns whether it ran: <see langword="false"/> when the host has no
	/// such command or does not allow it, or <see langword="null"/> to leave out the command that runs an editor
	/// command by id.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The host decides which ids an agent may run, because the callback is the only way the command reaches
	/// an editor action. A host that wants to give a reason for a refusal throws
	/// <see cref="CommandUnavailableException"/> with it instead of answering <see langword="false"/>.
	/// </para>
	/// <para>
	/// A run that the callback starts is nested in the run of <c>editor.runCommand</c>.
	/// The approval of the agent bridge covers that one command. It neither asks about the id it names nor keeps
	/// the turn of the actions for it, so the callback answers <see langword="false"/> for every id that the user
	/// has not accepted with that approval, such as one that closes, reverts or deletes.
	/// </para>
	/// </remarks>
	public Func<string, CancellationToken, Task<bool>>? TryRunCommandAsync { get; init; }

	/// <summary>
	/// Reads the text of a document as the user sees it now, or returns <see langword="null"/> when the host
	/// cannot read it.
	/// </summary>
	/// <remarks>
	/// The text is the unsaved text of an open document and the file otherwise. Without this hook,
	/// the commands that work on the text of a document are left out. The text of an open document includes
	/// the edits that the editor has not yet published to a document store, so a change proposed against it leaves
	/// out nothing the user typed.
	/// </remarks>
	public Func<DocumentUri, CancellationToken, Task<string?>>? ReadTextAsync { get; init; }

	/// <summary>
	/// Reads the version of the text of an open document as the host numbers it now, or returns <see langword="null"/>
	/// when the host numbers no such document.
	/// </summary>
	/// <remarks>
	/// The hook itself may be <see langword="null"/>, which reports no versions.
	/// The number is the one that <see cref="DocumentDiagnostics.Version"/> names, so an agent that edited a document
	/// compares the version that <c>editor.getContext</c> or <c>editor.proposeChange</c> reports with the version
	/// of a diagnostics answer. The text it numbers includes the edits that the editor has not yet published
	/// to a document store, so the version follows what the user sees.
	/// </remarks>
	public Func<DocumentUri, CancellationToken, Task<long?>>? GetDocumentVersionAsync { get; init; }

	/// <summary>
	/// Reads the diagnostics of a document, open or not, or returns <see langword="null"/> when the host has no answer
	/// for it.
	/// </summary>
	/// <remarks>
	/// <see langword="null"/> itself leaves out the command that reads the diagnostics of a document. The host decides
	/// what a document that is not open reports, because only a source that analyzes the workspace knows.
	/// An empty answer for such a document means that the source holds no diagnostic, not that the document
	/// was analyzed.
	/// </remarks>
	public Func<DocumentUri, CancellationToken, Task<DocumentDiagnostics?>>? GetDiagnosticsAsync { get; init; }

	/// <summary>
	/// Reads the diagnostics of every document that has some, open or not, or <see langword="null"/> to leave
	/// out the command that reads the diagnostics of the workspace.
	/// </summary>
	/// <remarks>
	/// A document without a diagnostic is not listed. The commands drop a document outside the workspace root folders.
	/// </remarks>
	public Func<CancellationToken, Task<IReadOnlyList<DocumentDiagnostics>>>? GetWorkspaceDiagnosticsAsync { get; init; }

	/// <summary>
	/// Returns the provider that lists the symbols of a document, or <see langword="null"/> when none serves it.
	/// </summary>
	/// <remarks>
	/// <see langword="null"/> itself leaves out the command that lists the symbols of a document.
	/// The hook needs <see cref="ReadTextAsync"/>. A host picks the provider by the language of the document,
	/// which is why the callback takes the document.
	/// </remarks>
	public Func<DocumentUri, IDocumentSymbolProvider?>? GetDocumentSymbolProvider { get; init; }

	/// <summary>
	/// Returns the providers that search the symbols of the workspace, or <see langword="null"/> to leave
	/// out the command that searches them.
	/// </summary>
	/// <remarks>
	/// The callback runs for each search, so a host that starts and stops its language servers answers with the ones
	/// that run now. An empty list makes the command end as unavailable.
	/// </remarks>
	public Func<IReadOnlyList<IWorkspaceSymbolProvider>>? GetWorkspaceSymbolProviders { get; init; }

	/// <summary>
	/// Shows a proposed change for the user to accept or reject, and returns what the user decided for each document
	/// once the review ends.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The command waits for the answer, so the callback returns when the user
	/// has closed the review, not when it opens. A document that no editor shows may need opening before the review
	/// can diff it, which is the host's to do. The documents of the request all differ from their current text.
	/// </para>
	/// <para>
	/// The callback ends the review when its token is canceled, because an agent that gives up the call does not wait
	/// for the user.
	/// </para>
	/// <para>
	/// <see langword="null"/> leaves out the command that proposes a change.
	/// The hook needs <see cref="ReadTextAsync"/>.
	/// </para>
	/// </remarks>
	public Func<ChangeReviewRequest, CancellationToken, Task<IReadOnlyList<DocumentReviewDecision>>>? ReviewChangeAsync { get; init; }
}

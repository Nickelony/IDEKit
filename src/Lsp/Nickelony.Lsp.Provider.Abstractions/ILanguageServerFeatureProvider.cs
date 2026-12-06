using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>
/// Defines the language-neutral provider contract a text editor uses to obtain language features
/// from a language server.
/// </summary>
/// <remarks>
/// <para>
/// The provider implements each feature interface it extends, so a host mocks only the interface of the feature
/// that it reads. A fake or a decorator of the whole contract derives from <see cref="LanguageServerFeatureProviderBase"/>,
/// which answers the fallback of every member, and overrides what it serves.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The server pushes diagnostics (<see cref="IDiagnosticsSource"/>),
/// semantic tokens (<see cref="ISemanticTokensSource"/>) and the diagnostics of unopened documents
/// (<see cref="IWorkspaceDiagnosticsSource"/>).
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ILanguageServerCapabilitiesSource"/> publishes the advertised capabilities, and the documents a host
/// mirrors arrive through <see cref="IDocumentSynchronizationTarget"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A document is identified by its <see cref="Nickelony.Toolkit.LocalPaths.DocumentUri"/>. A call about a document
/// whose scheme the provider does not serve is logged and returns its documented fallback, as does a feature
/// that the server does not advertise.
/// </description>
/// </item>
/// </list>
/// <para>
/// A resolver, such as <see cref="ICodeActionResolver"/> or <see cref="IInlayHintResolver"/>, is an opt-in sibling
/// that a host reads with a type test, for example <c>provider as ICodeActionResolver</c>, because resolving an item
/// depends on the server that offered it. The base interfaces do not grow after publication, because a new
/// base interface would add abstract members to every implementer, so a feature added later arrives as a sibling
/// interface that the provider also implements. A decorator or a fake that does not implement it stays valid,
/// as the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ArchitectureEvolutionGuide.md#evolution-after-publication">evolution rules</see>
/// allow.
/// </para>
/// </remarks>
public interface ILanguageServerFeatureProvider
	: IDisposable,
		IAsyncDisposable,
		ICompletionProvider,
		IHoverProvider,
		IDefinitionProvider,
		ITypeDefinitionProvider,
		IDeclarationProvider,
		IImplementationProvider,
		ISignatureHelpProvider,
		ICodeActionProvider,
		IDocumentSymbolProvider,
		IWorkspaceSymbolStreamingProvider,
		IWorkspaceSymbolReadiness,
		IReferenceProvider,
		IDocumentHighlightProvider,
		ISelectionRangeProvider,
		IDocumentLinkProvider,
		IInlayHintProvider,
		IInlineCompletionProvider,
		ICodeLensProvider,
		IDocumentColorProvider,
		IColorPresentationProvider,
		ILinkedEditingRangeProvider,
		IInlineValueProvider,
		ICallHierarchyProvider,
		ITypeHierarchyProvider,
		IRenameProvider,
		IFormattingProvider,
		IRangeFormattingProvider,
		IOnTypeFormattingProvider,
		IFoldingRangeProvider,
		IDiagnosticsSource,
		IWorkspaceDiagnosticsSource,
		IFeatureRefreshSource,
		ISemanticTokensSource,
		ILanguageServerCapabilitiesSource,
		IDocumentSynchronizationTarget,
		IWorkspaceFolderTarget,
		IWillSaveTarget,
		IFileOperationTarget,
		ISemanticTokensRangeTarget
{
	/// <summary>Whether a ready language-server session is available to serve requests.</summary>
	/// <remarks>
	/// This is <see langword="false"/> before lazy startup, while the provider is starting or restarting,
	/// when no session is available, and after disposal. The property reports a state to show, such as an enabled
	/// or a disabled menu entry. A request, an open or an update starts a stopped server, so a host that gates
	/// its requests on this property opens its documents first; before the first of them the property reads
	/// <see langword="false"/> and nothing starts the server.
	/// </remarks>
	bool IsAvailable { get; }

	/// <summary>Raised when the provider reports a language-server startup failure.</summary>
	/// <remarks>
	/// The event is raised at most once for transient failures and at most once more when failures become persistent.
	/// A successful start resets both, so a later failure is reported again. The event is raised synchronously on the
	/// thread that reports the change, possibly while the provider holds its startup lock, so a handler returns
	/// promptly and posts UI work to the thread of its view.
	/// </remarks>
	event EventHandler<StartupFailedEventArgs>? StartupFailed;

	/// <summary>
	/// Raised when the workspace file watcher cannot be started or recovered and external changes are not forwarded.
	/// </summary>
	/// <remarks>
	/// Raised once per unresolved failure; a successful automatic recovery suppresses it. An initial creation
	/// or activation failure is reported directly because there is no watcher to recover. A missing workspace root
	/// is logged and does not raise this event. The event is raised synchronously on the thread that reports the
	/// change, possibly while the provider holds its startup lock, so a handler returns promptly and posts UI work to
	/// the thread of its view.
	/// </remarks>
	event EventHandler<WorkspaceFileWatchFailedEventArgs>? WorkspaceFileWatchFailed;
}

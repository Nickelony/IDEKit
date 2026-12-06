using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.Lsp.Provider;

public sealed partial class LanguageServerFeatureProvider
{
	/// <inheritdoc/>
	/// <remarks>
	/// The event is raised synchronously on the thread that produced the diagnostics,
	/// whether a published payload, a pull, or a rename. For a published payload, the diagnostic mapping
	/// and every subscriber handler run before the next payload for the same client is dispatched, so a slow mapping
	/// or handler applies back-pressure to diagnostics delivery for that client. Handlers must therefore be cheap
	/// and must not block.
	/// </remarks>
	public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged
	{
		add => Composition.DiagnosticsSource.DiagnosticsChanged += value;
		remove => Composition.DiagnosticsSource.DiagnosticsChanged -= value;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The event is raised only when <see cref="LanguageServerFeatureProviderOptions.ReportWorkspaceDiagnostics"/>
	/// is set.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// It names the document by the URI the server sent, which is the key <see cref="GetWorkspaceDiagnostics"/>
	/// lists it under, also for the empty set that an empty report raises and that the host opening
	/// the document raises. A report that equals the stored set raises nothing.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The event is raised synchronously on the thread that applies the change. That is the thread
	/// that reads the server's messages for a publication and for a streamed batch of a pull, with the back-pressure
	/// that <see cref="DiagnosticsChanged"/> describes. The final answer of a pull is raised on a thread-pool thread.
	/// For the empty set after the host opens the document, the thread that refreshes the document or reads a payload
	/// for it raises the event.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public event EventHandler<WorkspaceDiagnosticsChangedEventArgs>? WorkspaceDiagnosticsChanged
	{
		add => Composition.DiagnosticsSource.WorkspaceDiagnosticsChanged += value;
		remove => Composition.DiagnosticsSource.WorkspaceDiagnosticsChanged -= value;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The read never starts the server, and it returns an empty dictionary when the option is off, before the first
	/// publication and after disposal. A document the host tracks is not listed.
	/// </remarks>
	public IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> GetWorkspaceDiagnostics() =>
		Composition.DiagnosticsSource.GetWorkspaceDiagnostics();

	/// <inheritdoc/>
	/// <remarks>
	/// A supported document's tokens refresh after each successful open or change synchronization
	/// and after a restart reopen, and a server refresh request re-requests the full set. The event is raised
	/// when a refreshed set is stored, when a rename carries a document's cached tokens to its new path,
	/// and with an empty list when a content-changing rename clears them. A failed refresh keeps the last cached tokens
	/// and raises nothing. The event is raised on a thread of the provider's choosing, so a handler marshals to the
	/// thread of its view and returns quickly.
	/// </remarks>
	public event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged
	{
		add => Composition.SemanticTokensSource.SemanticTokensChanged += value;
		remove => Composition.SemanticTokensSource.SemanticTokensChanged -= value;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The read never starts the server, and it returns
	/// an empty set before the first diagnostics arrive and after disposal. On a document URI whose scheme the profile
	/// does not serve the read degrades to an empty set, and the provider logs the URI. The version of the set
	/// is the <c>documentVersion</c> that <see cref="OpenDocument"/> or <see cref="UpdateDocument"/>
	/// stated for the text that the provider had mirrored to the server when the diagnostics arrived,
	/// also when the host stated newer text since, and <see langword="null"/> for a text the host stated
	/// no version for. The diagnostics and the version come from one read, and <see cref="DiagnosticsChanged"/> carries
	/// the same version.
	/// </remarks>
	public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return Composition.DiagnosticsSource.GetDiagnostics(documentUri);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A session without full semantic-token support never raises <see cref="SemanticTokensChanged"/>
	/// and reads an empty set. On a document URI whose scheme the profile does not serve the read
	/// degrades to an empty set, and the provider logs the URI. The version of the set is the <c>documentVersion</c>
	/// that <see cref="OpenDocument"/> or <see cref="UpdateDocument"/> stated for the text the server computed
	/// the tokens for, also when the host stated newer text since, and <see langword="null"/> for a text the host
	/// stated no version for or a stated version below zero.
	/// </remarks>
	public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return Composition.SemanticTokensSource.GetSemanticTokens(documentUri);
	}
}

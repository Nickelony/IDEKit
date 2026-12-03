using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Sends the open, change, close, or save notification that a document-synchronization directive stands for.
/// </summary>
/// <remarks>
/// <para>
/// Which notifications a server receives follows the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoringRecipeGuide.md#4-document-synchronization">document synchronization rules</see>:
/// the open and the close follow the <c>openClose</c> option alone, the change follows the synchronization mode alone,
/// and a save reaches only a server that asked for it.
/// </para>
/// <para>
/// A change that the synchronization mode cannot express is skipped. The first skipped change of a connection
/// generation is logged at warning level and the later ones at debug level, so a session without a mode does not emit
/// one warning per keystroke.
/// </para>
/// </remarks>
internal sealed class DocumentNotificationSender
{
	private readonly ProviderContext _context;
	private readonly ILanguageServerClient? _client;
	private readonly Func<DocumentUri, string> _getLanguageId;

	// The connection generation whose first no-synchronization-mode change skip was logged at warning level; later
	// skips on the same generation drop to debug so a per-keystroke warning is not emitted.
	private long _changeSkipWarningConnectionGeneration = long.MinValue;

	/// <param name="context">
	/// The client, the logger and the display name the notifications and their log text use.
	/// </param>
	/// <param name="getLanguageId">
	/// Returns the language identifier sent as the <c>languageId</c> of an opened document.
	/// </param>
	internal DocumentNotificationSender(ProviderContext context, Func<DocumentUri, string> getLanguageId)
	{
		_context = context;
		_client = context.Client;
		_getLanguageId = getLanguageId;
	}

	/// <summary>
	/// Whether the server receives the open and the close notifications: it does unless it asked for neither.
	/// </summary>
	internal bool SendsOpenAndClose => _client is null || _client.NegotiatedCapabilities.SupportsDidOpenClose != false;

	/// <summary>
	/// Sends the notification for one synchronization directive; a change for a session without a negotiated
	/// synchronization mode is skipped and logged.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when a notification was delivered; otherwise, <see langword="false"/>
	/// (no client is configured, a change cannot be expressed by the negotiated synchronization mode, or the server
	/// asked for no save or for no open and close).
	/// </returns>
	internal async Task<bool> SendAsync(DocumentSynchronizationDirective request, CancellationToken cancellationToken)
	{
		if (_client is null)
			return false;

		if (request.Kind == DocumentSynchronizationKind.Close)
		{
			if (!SendsOpenAndClose)
				return false;

			await _client
				.SendNotificationAsync(
					LspMethodNames.DidClose,
					new DidCloseTextDocumentParams(new TextDocumentIdentifier(request.Document.DocumentUri.ToString())),
					cancellationToken
				)
				.ConfigureAwait(false);

			return true;
		}

		if (request.Kind == DocumentSynchronizationKind.Open)
		{
			if (!SendsOpenAndClose)
				return false;

			// The tracker committed the open before this send, and a server that never saw it would get changes for a document it
			// does not hold.

			// The send waits only for the client to hand the message to the connection, so the token does not cancel it; a
			// connection that ends fails it, and the caller's invalidation reopens the document on the next one.
			await _client
				.SendNotificationAsync(
					LspMethodNames.DidOpen,

					new DidOpenTextDocumentParams(
						new TextDocumentItemPayload(
							Uri: request.Document.DocumentUri.ToString(),
							LanguageId: _getLanguageId(request.Document.DocumentUri),
							Version: request.Document.Version,
							Text: request.Document.Content
						)
					),

					CancellationToken.None
				)
				.ConfigureAwait(false);

			return true;
		}

		if (request.Kind == DocumentSynchronizationKind.Save)
		{
			NegotiatedServerCapabilities negotiated = _client.NegotiatedCapabilities;

			if (!negotiated.SupportsDidSave)
				return false;

			await _client
				.SendNotificationAsync(
					LspMethodNames.DidSave,

					new DidSaveTextDocumentParams(
						new TextDocumentIdentifier(request.Document.DocumentUri.ToString()),
						negotiated.DidSaveIncludesText ? request.Document.Content : null
					),

					cancellationToken
				)
				.ConfigureAwait(false);

			return true;
		}

		if (request.Kind != DocumentSynchronizationKind.Change)
			return false;

		// A session without a negotiated synchronization mode cannot express the change and may also report
		// None after its active connection was detached. Skip the change with a warning instead of failing the
		// operation: the tracked content stays committed, nothing is sent while the mode is unavailable, and
		// the next session re-establishes the full content through the restart replay.
		if (_client.NegotiatedCapabilities.TextDocumentSyncKind == TextDocumentSyncKind.None)
		{
			long connectionGeneration = _client.ConnectionGeneration;

			// Log the first skip on a connection generation at warning level and later skips at debug, so a session
			// that negotiated no synchronization mode does not emit one warning per keystroke.
			if (Interlocked.Exchange(ref _changeSkipWarningConnectionGeneration, connectionGeneration) != connectionGeneration)
			{
				_context.Logger.LogWarning(
					"{DisplayName} skipped a document change for '{DocumentUri}' because the language server session negotiated no document synchronization mode.",
					_context.ProviderDisplayName,
					request.Document.DocumentUri
				);
			}
			else
			{
				_context.Logger.LogDebug(
					"{DisplayName} skipped a document change for '{DocumentUri}' because the language server session negotiated no document synchronization mode.",
					_context.ProviderDisplayName,
					request.Document.DocumentUri
				);
			}

			return false;
		}

		TextDocumentContentChangeEventPayload contentChange = _client.NegotiatedCapabilities.TextDocumentSyncKind switch
		{
			TextDocumentSyncKind.Incremental when request.ChangeEdit is { } changeEdit => new(
				changeEdit.Text,
				ProtocolRangeConversion.ToProtocolRange(changeEdit.Range)
			),

			// Full synchronization, and incremental requests without a computed range, send the whole content.
			_ => new(request.Document.Content),
		};

		await _client
			.SendNotificationAsync(
				LspMethodNames.DidChange,

				new DidChangeTextDocumentParams(
					new VersionedTextDocumentIdentifier(request.Document.DocumentUri.ToString(), request.Document.Version),
					[contentChange]
				),

				cancellationToken
			)
			.ConfigureAwait(false);

		return true;
	}
}

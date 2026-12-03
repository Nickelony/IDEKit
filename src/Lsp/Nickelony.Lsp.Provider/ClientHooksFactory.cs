using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Creates the client hooks that hand the server messages of a provider-created client to the host as shared models.
/// </summary>
/// <remarks>
/// The client hooks speak the protocol's wire types, and the host hooks of the provider speak the shared models,
/// so the factory converts both ways and leaves a client hook unset for each host hook that is unset.
/// That keeps the client's default for the message, and leaves off the capability that the hook would enable.
/// </remarks>
internal static class ClientHooksFactory
{
	/// <summary>Creates the client hooks for the host hooks of a provider.</summary>
	/// <param name="hooks">The host hooks.</param>
	/// <param name="identityPolicy">The identity that decides whether two edited URIs are one document.</param>
	/// <param name="logger">The logger that records an edit that the shared model cannot represent.</param>
	/// <param name="authority">What an edit target URI with a remote authority becomes.</param>
	/// <param name="maxLoggedTextCharacters">
	/// The most characters of server text one log line carries, or <see langword="null"/> for no cut.
	/// </param>
	/// <param name="isTracked">
	/// Tells whether the provider tracks a document that is no file, which an edit
	/// may name only then; or <see langword="null"/> for none.
	/// </param>
	/// <param name="positions">
	/// Converts the positions of an edit to the host's line numbering, or <see langword="null"/> for none.
	/// </param>
	/// <param name="observeProgress">
	/// Sees each work-done report before the host hook does, or <see langword="null"/> for none. A set observer
	/// installs the client's progress hook even when the host set none, so the client advertises work-done progress
	/// and a server reports its work.
	/// </param>
	/// <param name="allowsResourceOperations">
	/// Whether an edit that creates, renames or deletes a file reaches the host instead of being refused.
	/// </param>
	internal static LanguageServerClientHooks Create(
		LanguageServerFeatureProviderHooks hooks,
		DocumentIdentityPolicy identityPolicy,
		ILogger logger,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null,
		Func<DocumentUri, bool>? isTracked = null,
		ServerPositionMapper? positions = null,
		Action<WorkDoneProgress>? observeProgress = null,
		bool allowsResourceOperations = false
	)
	{
		return new LanguageServerClientHooks
		{
			ShowMessage = hooks.ShowMessage is { } showMessage ? parameters => ShowMessage(showMessage, parameters) : null,

			ShowMessageRequestAsync = hooks.ShowMessageRequestAsync is { } showMessageRequestAsync
				? (parameters, cancellationToken) => ShowMessageRequestAsync(showMessageRequestAsync, parameters, cancellationToken)
				: null,

			LogTrace = hooks.LogTrace is { } logTrace ? parameters => LogTrace(logTrace, parameters) : null,

			Progress =
				hooks.Progress is null && observeProgress is null ? null : parameters => ReportProgress(parameters, observeProgress, hooks.Progress),

			TelemetryEvent = hooks.TelemetryEvent,
			ServerMessageHandlers = hooks.ServerMessageHandlers,

			ShowDocumentAsync = hooks.ShowDocumentAsync is { } showDocumentAsync
				? (parameters, cancellationToken) => ShowDocumentAsync(hookAsync: showDocumentAsync, parameters, authority, positions, cancellationToken)
				: null,

			ApplyWorkspaceEditAsync = hooks.ApplyWorkspaceEditAsync is { } applyWorkspaceEditAsync
				? (parameters, cancellationToken) =>
					ApplyWorkspaceEditAsync(
						hookAsync: applyWorkspaceEditAsync,
						parameters,
						identityPolicy,
						logger,
						authority,
						maxLoggedTextCharacters,
						isTracked,
						positions,
						allowsResourceOperations,
						cancellationToken
					)
				: null,
		};
	}

	private static async Task<bool> ShowDocumentAsync(
		Func<ShowDocumentRequest, CancellationToken, Task<bool>> hookAsync,
		ShowDocumentParams parameters,
		FileUriAuthorityPolicy authority,
		ServerPositionMapper? positions,
		CancellationToken cancellationToken
	)
	{
		if (string.IsNullOrWhiteSpace(parameters.Uri))
			return false;

		DocumentUri.TryParse(parameters.Uri, authority, out DocumentUri? document);

		TextPositionRange? selection = ProtocolRangeConversion.TryGetTextPositionRange(parameters.Selection, out TextPositionRange range)
			? range
			: null;

		// The selection counts lines the way the server does, so it is converted over the text of the document when the provider tracks one.
		if (selection is { } serverSelection && document is not null && positions is not null)
			selection = positions.Begin().ToHost(document, serverSelection);

		var request = new ShowDocumentRequest(
			Uri: parameters.Uri,
			document,
			IsExternal: parameters.External == true,
			TakeFocus: parameters.TakeFocus == true,
			selection
		);

		return await hookAsync(request, cancellationToken).ConfigureAwait(false);
	}

	private static void ShowMessage(Action<WindowMessage> hook, WindowMessageParams parameters)
	{
		if (!string.IsNullOrWhiteSpace(parameters.Message))
			hook(new WindowMessage(WindowMessageKindConversion.FromProtocol(parameters.Type), parameters.Message));
	}

	private static void LogTrace(Action<ServerTraceMessage> hook, LogTraceParams parameters)
	{
		if (!string.IsNullOrWhiteSpace(parameters.Message))
			hook(new ServerTraceMessage(parameters.Message, parameters.Verbose));
	}

	private static async Task<MessageActionItemPayload?> ShowMessageRequestAsync(
		Func<WindowMessage, CancellationToken, Task<string?>> hookAsync,
		ShowMessageRequestParams parameters,
		CancellationToken cancellationToken
	)
	{
		if (string.IsNullOrWhiteSpace(parameters.Message))
			return null;

		string[] actions =
		[
			.. (parameters.Actions ?? [])
				.Select(static action => action.Title)
				.OfType<string>()
				.Where(static title => !string.IsNullOrWhiteSpace(title)),
		];

		var message = new WindowMessage(WindowMessageKindConversion.FromProtocol(parameters.Type), parameters.Message, actions);

		string? chosen = await hookAsync(message, cancellationToken).ConfigureAwait(false);

		// The client rejects a title that names none of the offered actions, so this conversion only wraps the title.
		return chosen is null ? null : new MessageActionItemPayload(chosen);
	}

	private static async Task<ApplyWorkspaceEditResponse> ApplyWorkspaceEditAsync(
		Func<WorkspaceEdit, CancellationToken, Task<bool>> hookAsync,
		ApplyWorkspaceEditParams parameters,
		DocumentIdentityPolicy identityPolicy,
		ILogger logger,
		FileUriAuthorityPolicy authority,
		int? maxLoggedTextCharacters,
		Func<DocumentUri, bool>? isTracked,
		ServerPositionMapper? positions,
		bool allowsResourceOperations,
		CancellationToken cancellationToken
	)
	{
		WorkspaceEdit? edit = WorkspaceEditParser.Parse(
			response: parameters.Edit,
			identityPolicy,
			logger,
			authority: authority,
			maxLoggedTextCharacters: maxLoggedTextCharacters,
			isTracked: isTracked,
			positions: positions,
			allowsResourceOperations: allowsResourceOperations
		);

		if (edit is null)
		{
			return new ApplyWorkspaceEditResponse(
				Applied: false,

				allowsResourceOperations
					? "The edit changes nothing, or it names a document that is neither a local file nor tracked, or a file operation on something that is no local file."
					: "The edit changes no text, or it contains a file operation or a document that is neither a local file nor tracked."
			);
		}

		bool applied = await hookAsync(edit, cancellationToken).ConfigureAwait(false);

		return applied
			? new ApplyWorkspaceEditResponse(Applied: true)
			: new ApplyWorkspaceEditResponse(Applied: false, "The host did not apply the edit.");
	}

	private static void ReportProgress(ProgressParams parameters, Action<WorkDoneProgress>? observe, Action<WorkDoneProgress>? hook)
	{
		WorkDoneProgress progress = ToProgress(parameters);

		observe?.Invoke(progress);
		hook?.Invoke(progress);
	}

	private static WorkDoneProgress ToProgress(ProgressParams parameters)
	{
		WorkDoneProgressPayload value = parameters.Value;

		WorkDoneProgressKind kind = value.Kind switch
		{
			"begin" => WorkDoneProgressKind.Begin,
			"end" => WorkDoneProgressKind.End,
			_ => WorkDoneProgressKind.Report,
		};

		return new WorkDoneProgress(Token: parameters.Token, kind, Title: value.Title, Message: value.Message, Percentage: value.Percentage);
	}
}

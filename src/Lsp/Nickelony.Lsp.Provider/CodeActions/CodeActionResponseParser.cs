using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class CodeActionResponseParser
{
	/// <summary>Parses code actions from an LSP code-action response into the shared action model.</summary>
	/// <returns>The parsed actions in response order, or an empty list when no usable action is present.</returns>
	/// <remarks>
	/// <para>
	/// One action's edit is independent of the other actions, so an edit that cannot be represented (an unsupported resource operation
	/// or an unresolvable target URI) drops that action only instead of failing the whole response. An action is kept when it carries an edit,
	/// a command that the server executes, or resolve data for a server that resolves actions; otherwise, it does nothing and is skipped.
	/// An action whose command the server does not execute, such as a command that the client is to interpret, is skipped whole.
	/// </para>
	/// <para>
	/// The shared action model carries no disabled state or per-action diagnostics, so a disabled action is surfaced
	/// as enabled without its explanation. Edit versions map through <paramref name="hostVersionOf"/>, and a target that is no file is a target
	/// only through <see cref="EditTargetPolicy.IsTracked"/>, as <see cref="WorkspaceEditParser"/> describes.
	/// </para>
	/// </remarks>
	internal static IReadOnlyList<CodeAction> Parse(
		CodeActionResponse? response,
		CodeActionRequest request,
		long connectionGeneration,
		NegotiatedServerCapabilities capabilities,
		DocumentIdentityPolicy documentIdentity,
		ILogger? logger = null,
		Func<DocumentUri, int, long?>? hostVersionOf = null,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null,
		EditTargetPolicy? targets = null
	)
	{
		if (response is null || response.CodeActions.Count == 0)
			return [];

		var result = new List<CodeAction>(response.CodeActions.Count);

		for (int i = 0; i < response.CodeActions.Count; i++)
		{
			CodeActionPayload payload = response.CodeActions[i];
			var offer = new CodeActionOffer(payload, DocumentUri: request.DocumentUri, DocumentText: request.DocumentText, connectionGeneration);

			if (
				ParseAction(payload, offer, capabilities, documentIdentity, logger, hostVersionOf, authority, maxLoggedTextCharacters, targets) is not { } action
			)
			{
				continue;
			}

			bool canBeResolved = payload.Data is not null && capabilities.SupportsCodeActionResolve;

			if (action.Edit is not null || action.Command is not null || canBeResolved)
				result.Add(action);
		}

		return result;
	}

	/// <summary>Parses the answer to a <c>codeAction/resolve</c> request into the shared action model.</summary>
	/// <returns>
	/// The resolved action, or <see langword="null"/> when the answer carries neither an edit nor a command that the server executes.
	/// </returns>
	/// <remarks>
	/// The server answers with the action it was asked about, so a title, a kind or a preferred flag that the answer omits is the offered one.
	/// </remarks>
	internal static CodeAction? ParseResolved(
		CodeActionPayload resolved,
		CodeActionOffer offer,
		NegotiatedServerCapabilities capabilities,
		DocumentIdentityPolicy documentIdentity,
		ILogger? logger = null,
		Func<DocumentUri, int, long?>? hostVersionOf = null,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null,
		EditTargetPolicy? targets = null
	)
	{
		CodeActionPayload payload = resolved with
		{
			Title = resolved.Title ?? offer.Payload.Title,
			Kind = resolved.Kind ?? offer.Payload.Kind,
			IsPreferred = resolved.IsPreferred ?? offer.Payload.IsPreferred,
		};

		CodeAction? action = ParseAction(
			payload,
			offer,
			capabilities,
			documentIdentity,
			logger,
			hostVersionOf,
			authority,
			maxLoggedTextCharacters,
			targets
		);

		return action is { Edit: not null } or { Command: not null } ? action : null;
	}

	private static CodeAction? ParseAction(
		CodeActionPayload payload,
		CodeActionOffer offer,
		NegotiatedServerCapabilities capabilities,
		DocumentIdentityPolicy documentIdentity,
		ILogger? logger,
		Func<DocumentUri, int, long?>? hostVersionOf,
		FileUriAuthorityPolicy authority,
		int? maxLoggedTextCharacters,
		EditTargetPolicy? targets
	)
	{
		if (string.IsNullOrWhiteSpace(payload.Title))
			return null;

		WorkspaceEdit? edit = null;

		if (payload.Edit is { } editPayload)
		{
			edit = WorkspaceEditParser.Parse(
				response: editPayload,
				documentIdentity,
				logger,
				hostVersionOf,
				authority,
				maxLoggedTextCharacters,
				isTracked: targets?.IsTracked,
				positions: targets?.Positions
			);

			if (edit is null)
			{
				logger?.LogWarning(
					"Ignoring code action '{Title}' because its workspace edit could not be represented.",
					TextTruncator.Truncate(payload.Title, maxLoggedTextCharacters)
				);

				return null;
			}
		}

		CodeActionCommand? command = null;

		if (payload.Command is { } commandPayload)
		{
			if (commandPayload.Command is not { } name || !capabilities.ExecuteCommands.Contains(name, StringComparer.Ordinal))
			{
				logger?.LogDebug(
					"Ignoring code action '{Title}' because the server does not execute its command '{Command}'.",
					TextTruncator.Truncate(payload.Title, maxLoggedTextCharacters),
					TextTruncator.Truncate(commandPayload.Command, maxLoggedTextCharacters)
				);

				return null;
			}

			command = new CodeActionCommand(
				string.IsNullOrWhiteSpace(commandPayload.Title) ? payload.Title : commandPayload.Title,
				name,
				commandPayload.Arguments is { } arguments ? [.. arguments.Select(static argument => (object?)argument)] : null
			);
		}

		return new CodeAction(title: payload.Title, edit, kind: payload.Kind, isPreferred: payload.IsPreferred == true, data: offer, command);
	}
}

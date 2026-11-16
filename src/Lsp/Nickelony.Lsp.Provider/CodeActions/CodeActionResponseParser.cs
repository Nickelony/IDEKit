using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class CodeActionResponseParser
{
	/// <summary>Parses code actions from an LSP code-action response into the shared action model.</summary>
	/// <returns>The parsed actions in response order, or an empty list when no usable action is present.</returns>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The edit of one action is independent of the other actions, so an edit that cannot be represented,
	/// such as a resource operation the host did not opt in to or an unresolvable target URI, drops that action
	/// only instead of failing the whole response.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An action is kept when it carries an edit, a command that the server executes, or resolve data for a server
	/// that resolves actions. Otherwise, it does nothing and is skipped.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An action whose command the server does not execute, such as a command that the client is to interpret,
	/// is skipped whole unless <paramref name="clientCodeActions"/> builds the actions to offer in its place.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The shared action model carries no disabled state or per-action diagnostics, so a disabled action is surfaced
	/// as enabled without its explanation.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// Edit versions map through <see cref="EditTargetPolicy.HostVersionOf"/>, and a target that is no file is a target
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
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null,
		EditTargetPolicy? targets = null,
		Func<ClientCodeCommand, IReadOnlyList<ClientCodeAction>?>? clientCodeActions = null
	)
	{
		if (response is null || response.CodeActions.Count == 0)
			return [];

		var result = new List<CodeAction>(response.CodeActions.Count);

		for (int i = 0; i < response.CodeActions.Count; i++)
		{
			CodeActionPayload payload = response.CodeActions[i];
			var offer = new CodeActionOffer(payload, DocumentUri: request.DocumentUri, DocumentText: request.DocumentText, connectionGeneration);

			// A command that only the client can run is offered as the actions the profile builds from it, and is skipped otherwise.
			if (
				clientCodeActions is not null
				&& capabilities.SupportsCodeActionResolve
				&& IsClientCommand(payload, capabilities)
				&& Expand(payload, offer, clientCodeActions, logger, maxLoggedTextCharacters) is { Count: > 0 } expanded
			)
			{
				result.AddRange(expanded);
				continue;
			}

			if (ParseAction(payload, offer, capabilities, documentIdentity, logger, authority, maxLoggedTextCharacters, targets) is not { } action)
				continue;

			bool canBeResolved = payload.Data is not null && capabilities.SupportsCodeActionResolve;

			if (action.Edit is not null || action.Command is not null || canBeResolved)
				result.Add(action);
		}

		return result;
	}

	/// <summary>Parses the answer to a <c>codeAction/resolve</c> request into the shared action model.</summary>
	/// <returns>
	/// The resolved action, or <see langword="null"/> when the answer carries neither an edit nor a command
	/// that the server executes.
	/// </returns>
	/// <remarks>
	/// The server answers with the action it was asked about, so a title, a kind or a preferred flag that the answer
	/// omits is the offered one.
	/// </remarks>
	internal static CodeAction? ParseResolved(
		CodeActionPayload resolved,
		CodeActionOffer offer,
		NegotiatedServerCapabilities capabilities,
		DocumentIdentityPolicy documentIdentity,
		ILogger? logger = null,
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

		CodeAction? action = ParseAction(payload, offer, capabilities, documentIdentity, logger, authority, maxLoggedTextCharacters, targets);

		return action is { Edit: not null } or { Command: not null } ? action : null;
	}

	private static bool IsClientCommand(CodeActionPayload payload, NegotiatedServerCapabilities capabilities)
	{
		return !string.IsNullOrWhiteSpace(payload.Title)
			&& payload.Command is { Command: { } name }
			&& !capabilities.ExecuteCommands.Contains(name, StringComparer.Ordinal);
	}

	private static List<CodeAction>? Expand(
		CodeActionPayload payload,
		CodeActionOffer offer,
		Func<ClientCodeCommand, IReadOnlyList<ClientCodeAction>?> clientCodeActions,
		ILogger? logger,
		int? maxLoggedTextCharacters
	)
	{
		IReadOnlyList<ClientCodeAction>? entries;

		try
		{
			// The caller has checked that the title is not blank and that the payload has a command.
			CommandPayload command = payload.Command.GetValueOrDefault();

			entries = clientCodeActions(
				new ClientCodeCommand(
					Title: payload.Title ?? string.Empty,
					Kind: payload.Kind,
					Name: command.Command ?? string.Empty,
					Arguments: command.Arguments ?? []
				)
			);
		}
		catch (Exception exception)
		{
			logger?.LogWarning(
				exception,
				"Ignoring code action '{Title}' because its profile could not build the client-side actions of its command.",
				TextTruncator.Truncate(payload.Title, maxLoggedTextCharacters)
			);

			return null;
		}

		if (entries is null)
			return null;

		var actions = new List<CodeAction>(entries.Count);

		for (int i = 0; i < entries.Count; i++)
		{
			if (ToCodeAction(entries[i], offer) is { } action)
				actions.Add(action);
		}

		return actions;
	}

	private static CodeAction? ToCodeAction(ClientCodeAction entry, CodeActionOffer offer)
	{
		if (entry.Children.Count > 0)
		{
			var children = new List<CodeAction>(entry.Children.Count);

			for (int i = 0; i < entry.Children.Count; i++)
			{
				if (ToCodeAction(entry.Children[i], offer) is { } child)
					children.Add(child);
			}

			return children.Count == 0 ? null : new CodeAction(entry.Title, kind: entry.Kind) { Children = children };
		}

		if (entry.ResolveParameters is not { } parameters)
			return null;

		CodeActionOffer entryOffer = offer with
		{
			Payload = new CodeActionPayload { Title = entry.Title, Kind = entry.Kind },
			Resolution = new CodeActionResolveDescriptor(entry.ResolveMethod, parameters),
		};

		return new CodeAction(entry.Title, kind: entry.Kind, data: entryOffer);
	}

	private static CodeAction? ParseAction(
		CodeActionPayload payload,
		CodeActionOffer offer,
		NegotiatedServerCapabilities capabilities,
		DocumentIdentityPolicy documentIdentity,
		ILogger? logger,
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
				hostVersionOf: targets?.HostVersionOf,
				authority,
				maxLoggedTextCharacters,
				isTracked: targets?.IsTracked,
				positions: targets?.Positions,
				allowsResourceOperations: targets?.AllowsResourceOperations == true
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

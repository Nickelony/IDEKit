using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Sends the document and workspace requests of the protocol with typed parameters and a typed result.
/// </summary>
/// <remarks>
/// <para>
/// Each method pairs a method name of <see cref="LspMethodNames"/> with the parameter and result types
/// of the wire, and forwards to <see cref="ILanguageServerClient.SendRequestAsync{TResult}"/>, so a fake or a decorator
/// of the interface sees the same call. The exceptions, including the <see cref="System.Text.Json.JsonException"/> of an
/// answer that does not read as the result type, the missing request timeout and the <see langword="null"/>
/// result follow that member: a result is <see langword="null"/> when the server answered with JSON <c>null</c>.
/// </para>
/// <para>
/// A method that sends
/// a request is named <c>Request{Name}Async</c> for the <see cref="LspMethodNames"/> constant <c>{Name}</c> it sends,
/// so its number is the specification's: <c>RequestDocumentSymbolAsync</c> sends <c>textDocument/documentSymbol</c>
/// and <c>RequestReferencesAsync</c> sends <c>textDocument/references</c>. A method that resolves an item
/// is named <c>Resolve{Item}Async</c>.
/// </para>
/// <para>
/// A request that no method here models goes
/// through <see cref="ILanguageServerClient.SendRequestAsync{TResult}"/> directly.
/// </para>
/// </remarks>
public static class LanguageServerClientExtensions
{
	/// <summary>Sends <c>textDocument/completion</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the position and the trigger of the request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The completion list, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<CompletionResponse?> RequestCompletionAsync(
		this ILanguageServerClient client,
		CompletionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<CompletionResponse?>(LspMethodNames.Completion, parameters, cancellationToken);
	}

	/// <summary>Sends <c>completionItem/resolve</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="item">The item to resolve, as the server sent it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The resolved item, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="client"/> or <paramref name="item"/> is <see langword="null"/>.
	/// </exception>
	public static Task<CompletionItemPayload?> ResolveCompletionItemAsync(
		this ILanguageServerClient client,
		CompletionItemPayload item,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(item);

		return client.SendRequestAsync<CompletionItemPayload?>(LspMethodNames.CompletionResolve, item, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/codeAction</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the range and the context of the request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The code actions, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<CodeActionResponse?> RequestCodeActionAsync(
		this ILanguageServerClient client,
		CodeActionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<CodeActionResponse?>(LspMethodNames.CodeAction, parameters, cancellationToken);
	}

	/// <summary>Sends <c>codeAction/resolve</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="action">The action to resolve, as the server sent it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The resolved action, or <see langword="null"/> when the server answered with JSON <c>null</c>. The answer binds
	/// straight into <see cref="CodeActionPayload"/>, so its <see cref="CodeActionPayload.Title"/> is
	/// <see langword="null"/> when the server leaves it out.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="client"/> or <paramref name="action"/> is <see langword="null"/>.
	/// </exception>
	public static Task<CodeActionPayload?> ResolveCodeActionAsync(
		this ILanguageServerClient client,
		CodeActionPayload action,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(action);

		return client.SendRequestAsync<CodeActionPayload?>(LspMethodNames.CodeActionResolve, action, cancellationToken);
	}

	/// <summary>Sends <c>workspace/executeCommand</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The command and its arguments.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The result the command returned, which is <see langword="null"/> for a command that returns none.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<JsonElement?> RequestExecuteCommandAsync(
		this ILanguageServerClient client,
		ExecuteCommandParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<JsonElement?>(LspMethodNames.ExecuteCommand, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/documentSymbol</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document to list the symbols of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The symbols, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<DocumentSymbolResponse?> RequestDocumentSymbolAsync(
		this ILanguageServerClient client,
		DocumentSymbolParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<DocumentSymbolResponse?>(LspMethodNames.DocumentSymbol, parameters, cancellationToken);
	}

	/// <summary>Sends <c>workspace/symbol</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The query to search the workspace for.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The matching symbols, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<WorkspaceSymbolResponse?> RequestWorkspaceSymbolAsync(
		this ILanguageServerClient client,
		WorkspaceSymbolParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<WorkspaceSymbolResponse?>(LspMethodNames.WorkspaceSymbol, parameters, cancellationToken);
	}

	/// <summary>Sends <c>workspaceSymbol/resolve</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="symbol">The symbol to resolve, as the server sent it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The resolved symbol, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="client"/> or <paramref name="symbol"/> is <see langword="null"/>.
	/// </exception>
	public static Task<WorkspaceSymbolPayload?> ResolveWorkspaceSymbolAsync(
		this ILanguageServerClient client,
		WorkspaceSymbolPayload symbol,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(symbol);

		return client.SendRequestAsync<WorkspaceSymbolPayload?>(LspMethodNames.WorkspaceSymbolResolve, symbol, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/formatting</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the formatting options.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edits that format the document, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<TextEditPayload>?> RequestFormattingAsync(
		this ILanguageServerClient client,
		DocumentFormattingParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<TextEditPayload[]?>(LspMethodNames.Formatting, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/documentHighlight</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position of the symbol.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The occurrences of the symbol, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<DocumentHighlightPayload>?> RequestDocumentHighlightAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<DocumentHighlightPayload[]?>(LspMethodNames.DocumentHighlight, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/selectionRange</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the positions to answer a chain of enclosing ranges for.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// One chain for each position, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<SelectionRangePayload>?> RequestSelectionRangeAsync(
		this ILanguageServerClient client,
		SelectionRangeParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<SelectionRangePayload[]?>(LspMethodNames.SelectionRange, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/documentLink</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document to list the links of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The links of the document, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<DocumentLinkPayload>?> RequestDocumentLinkAsync(
		this ILanguageServerClient client,
		DocumentLinkParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<DocumentLinkPayload[]?>(LspMethodNames.DocumentLink, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>documentLink/resolve</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="link">The link to resolve, as the server sent it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The resolved link, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="client"/> or <paramref name="link"/> is <see langword="null"/>.
	/// </exception>
	public static Task<DocumentLinkPayload?> ResolveDocumentLinkAsync(
		this ILanguageServerClient client,
		DocumentLinkPayload link,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(link);

		return client.SendRequestAsync<DocumentLinkPayload?>(LspMethodNames.DocumentLinkResolve, link, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/inlayHint</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the range to list the hints of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The hints of the range, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<InlayHintPayload>?> RequestInlayHintAsync(
		this ILanguageServerClient client,
		InlayHintParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<InlayHintPayload[]?>(LspMethodNames.InlayHint, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/inlineValue</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the range to list the values of, and the stopped debugger.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The values of the range, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<InlineValuePayload>?> RequestInlineValueAsync(
		this ILanguageServerClient client,
		InlineValueParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<InlineValuePayload[]?>(LspMethodNames.InlineValue, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>inlayHint/resolve</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="hint">The hint to resolve, as the server sent it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The resolved hint, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="client"/> or <paramref name="hint"/> is <see langword="null"/>.
	/// </exception>
	public static Task<InlayHintPayload?> ResolveInlayHintAsync(
		this ILanguageServerClient client,
		InlayHintPayload hint,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(hint);

		return client.SendRequestAsync<InlayHintPayload?>(LspMethodNames.InlayHintResolve, hint, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/codeLens</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document to list the lenses of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The lenses of the document, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<CodeLensPayload>?> RequestCodeLensAsync(
		this ILanguageServerClient client,
		CodeLensParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<CodeLensPayload[]?>(LspMethodNames.CodeLens, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>codeLens/resolve</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="lens">The lens to resolve, as the server sent it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The resolved lens, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="client"/> or <paramref name="lens"/> is <see langword="null"/>.
	/// </exception>
	public static Task<CodeLensPayload?> ResolveCodeLensAsync(
		this ILanguageServerClient client,
		CodeLensPayload lens,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(lens);

		return client.SendRequestAsync<CodeLensPayload?>(LspMethodNames.CodeLensResolve, lens, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/prepareCallHierarchy</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to prepare the hierarchy at.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The items at the position, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<HierarchyItemPayload>?> RequestPrepareCallHierarchyAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<HierarchyItemPayload[]?>(LspMethodNames.PrepareCallHierarchy, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>callHierarchy/incomingCalls</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The item to list the callers of, as the server listed it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The callers of the item, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<CallHierarchyIncomingCallPayload>?> RequestCallHierarchyIncomingCallsAsync(
		this ILanguageServerClient client,
		HierarchyItemParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<CallHierarchyIncomingCallPayload[]?>(LspMethodNames.CallHierarchyIncomingCalls, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>callHierarchy/outgoingCalls</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The item to list the callees of, as the server listed it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The callees of the item, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<CallHierarchyOutgoingCallPayload>?> RequestCallHierarchyOutgoingCallsAsync(
		this ILanguageServerClient client,
		HierarchyItemParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<CallHierarchyOutgoingCallPayload[]?>(LspMethodNames.CallHierarchyOutgoingCalls, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/prepareTypeHierarchy</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to prepare the hierarchy at.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The items at the position, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<HierarchyItemPayload>?> RequestPrepareTypeHierarchyAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<HierarchyItemPayload[]?>(LspMethodNames.PrepareTypeHierarchy, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>typeHierarchy/supertypes</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The item to list the supertypes of, as the server listed it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The supertypes of the item, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<HierarchyItemPayload>?> RequestTypeHierarchySupertypesAsync(
		this ILanguageServerClient client,
		HierarchyItemParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<HierarchyItemPayload[]?>(LspMethodNames.TypeHierarchySupertypes, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>typeHierarchy/subtypes</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The item to list the subtypes of, as the server listed it.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The subtypes of the item, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<HierarchyItemPayload>?> RequestTypeHierarchySubtypesAsync(
		this ILanguageServerClient client,
		HierarchyItemParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<HierarchyItemPayload[]?>(LspMethodNames.TypeHierarchySubtypes, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/inlineCompletion</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the caret and the reason for the request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The suggestions, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<InlineCompletionResponse?> RequestInlineCompletionAsync(
		this ILanguageServerClient client,
		InlineCompletionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<InlineCompletionResponse?>(LspMethodNames.InlineCompletion, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/documentColor</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document to list the colors of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The colors of the document, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<ColorInformationPayload>?> RequestDocumentColorAsync(
		this ILanguageServerClient client,
		DocumentColorParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<ColorInformationPayload[]?>(LspMethodNames.DocumentColor, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/colorPresentation</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">
	/// The document, the color to present and the range of the text that stands for the color.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The presentations of the color, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<ColorPresentationPayload>?> RequestColorPresentationAsync(
		this ILanguageServerClient client,
		ColorPresentationParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<ColorPresentationPayload[]?>(LspMethodNames.ColorPresentation, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/linkedEditingRange</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to list the linked ranges of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The linked ranges, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<LinkedEditingRangesResponse?> RequestLinkedEditingRangeAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<LinkedEditingRangesResponse?>(LspMethodNames.LinkedEditingRange, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/rangeFormatting</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the range and the formatting options.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edits that format the range, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<TextEditPayload>?> RequestRangeFormattingAsync(
		this ILanguageServerClient client,
		DocumentRangeFormattingParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<TextEditPayload[]?>(LspMethodNames.RangeFormatting, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/onTypeFormatting</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">
	/// The document, the caret position, the typed character and the formatting options.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edits that format around the caret, or <see langword="null"/> when the server answered
	/// with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<TextEditPayload>?> RequestOnTypeFormattingAsync(
		this ILanguageServerClient client,
		DocumentOnTypeFormattingParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<TextEditPayload[]?>(LspMethodNames.OnTypeFormatting, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/willSaveWaitUntil</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document that is about to be saved and the reason.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edits to apply before the save, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<TextEditPayload>?> RequestWillSaveWaitUntilAsync(
		this ILanguageServerClient client,
		WillSaveTextDocumentParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<TextEditPayload[]?>(LspMethodNames.WillSaveWaitUntil, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>workspace/willCreateFiles</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The files that are about to be created.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edit to apply before the files are created, or <see langword="null"/> when the server answered
	/// with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<WorkspaceEditPayload?> RequestWillCreateFilesAsync(
		this ILanguageServerClient client,
		CreateFilesParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<WorkspaceEditPayload?>(LspMethodNames.WillCreateFiles, parameters, cancellationToken);
	}

	/// <summary>Sends <c>workspace/willRenameFiles</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The files that are about to be renamed.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edit to apply before the files are renamed, or <see langword="null"/> when the server answered
	/// with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<WorkspaceEditPayload?> RequestWillRenameFilesAsync(
		this ILanguageServerClient client,
		RenameFilesParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<WorkspaceEditPayload?>(LspMethodNames.WillRenameFiles, parameters, cancellationToken);
	}

	/// <summary>Sends <c>workspace/willDeleteFiles</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The files that are about to be deleted.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edit to apply before the files are deleted, or <see langword="null"/> when the server answered
	/// with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<WorkspaceEditPayload?> RequestWillDeleteFilesAsync(
		this ILanguageServerClient client,
		DeleteFilesParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<WorkspaceEditPayload?>(LspMethodNames.WillDeleteFiles, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/hover</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to describe.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The hover, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<HoverResponse?> RequestHoverAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<HoverResponse?>(LspMethodNames.Hover, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/definition</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to resolve.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The definition targets, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<DefinitionResponse?> RequestDefinitionAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<DefinitionResponse?>(LspMethodNames.Definition, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/typeDefinition</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to resolve.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The type definition targets, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<DefinitionResponse?> RequestTypeDefinitionAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<DefinitionResponse?>(LspMethodNames.TypeDefinition, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/declaration</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to resolve.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The declaration targets, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<DefinitionResponse?> RequestDeclarationAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<DefinitionResponse?>(LspMethodNames.Declaration, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/implementation</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position to resolve.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The implementation targets, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<DefinitionResponse?> RequestImplementationAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<DefinitionResponse?>(LspMethodNames.Implementation, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/references</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the position and whether to include the declaration.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The locations of the references, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<LocationPayload>?> RequestReferencesAsync(
		this ILanguageServerClient client,
		ReferenceParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return await client.SendRequestAsync<LocationPayload[]?>(LspMethodNames.References, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/prepareRename</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the position of the symbol to rename.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The range to rename, or <see langword="null"/> when the server answered with JSON <c>null</c>,
	/// which means no rename is valid there.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<PrepareRenameResponse?> RequestPrepareRenameAsync(
		this ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<PrepareRenameResponse?>(LspMethodNames.PrepareRename, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/rename</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the position and the new name.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The workspace edit that renames the symbol, or <see langword="null"/> when the server answered
	/// with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<WorkspaceEditPayload?> RequestRenameAsync(
		this ILanguageServerClient client,
		RenameParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<WorkspaceEditPayload?>(LspMethodNames.Rename, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/signatureHelp</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document, the position and the trigger of the request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The signature help, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<SignatureHelpPayload?> RequestSignatureHelpAsync(
		this ILanguageServerClient client,
		SignatureHelpParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<SignatureHelpPayload?>(LspMethodNames.SignatureHelp, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/foldingRange</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document to fold.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The folding ranges, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<FoldingRangePayload>?> RequestFoldingRangeAsync(
		this ILanguageServerClient client,
		FoldingRangeParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);

		return await client
			.SendRequestAsync<FoldingRangePayload[]?>(LspMethodNames.FoldingRange, parameters, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>Sends <c>textDocument/semanticTokens/full</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document to color.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The encoded tokens, or <see langword="null"/> when the server answered with JSON <c>null</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<SemanticTokensResponse?> RequestSemanticTokensFullAsync(
		this ILanguageServerClient client,
		SemanticTokensParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<SemanticTokensResponse?>(LspMethodNames.SemanticTokensFull, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/semanticTokens/full/delta</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the result id of the token set the client holds.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edits or the new tokens, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<SemanticTokensDeltaResponse?> RequestSemanticTokensFullDeltaAsync(
		this ILanguageServerClient client,
		SemanticTokensDeltaParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<SemanticTokensDeltaResponse?>(LspMethodNames.SemanticTokensFullDelta, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/semanticTokens/range</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the range to tokenize.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The encoded tokens of the range, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<SemanticTokensResponse?> RequestSemanticTokensRangeAsync(
		this ILanguageServerClient client,
		SemanticTokensRangeParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<SemanticTokensResponse?>(LspMethodNames.SemanticTokensRange, parameters, cancellationToken);
	}

	/// <summary>Sends <c>workspace/diagnostic</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">
	/// The result ids of the reports the caller holds, and the token of the partial results it wants.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The reports the response carries, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="client"/> or <paramref name="parameters"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A server that streams answers with an empty list and sends its reports to the subscriber
	/// of the partial-result token. The request can stay open until the server has something to report, so the caller
	/// owns its timeout.
	/// </remarks>
	public static Task<WorkspaceDiagnosticReportPayload?> RequestWorkspaceDiagnosticAsync(
		this ILanguageServerClient client,
		WorkspaceDiagnosticParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(parameters);

		return client.SendRequestAsync<WorkspaceDiagnosticReportPayload?>(LspMethodNames.WorkspaceDiagnostic, parameters, cancellationToken);
	}

	/// <summary>Sends <c>textDocument/diagnostic</c>.</summary>
	/// <param name="client">The client to send through.</param>
	/// <param name="parameters">The document and the identifier of the previous report.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The diagnostic report, or <see langword="null"/> when the server answered with JSON <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public static Task<DocumentDiagnosticReportPayload?> RequestDocumentDiagnosticAsync(
		this ILanguageServerClient client,
		DocumentDiagnosticParams parameters,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return client.SendRequestAsync<DocumentDiagnosticReportPayload?>(LspMethodNames.DocumentDiagnostic, parameters, cancellationToken);
	}
}

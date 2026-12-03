using System.Collections.Frozen;
using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Checks and copies the handlers that a host registers in
/// <see cref="LanguageServerClientHooks.ServerMessageHandlers"/>.
/// </summary>
internal static class ServerMessageHandlerValidation
{
	// Every method that the RPC target of the client answers; a test keeps the set equal to the methods that target declares.
	internal static readonly FrozenSet<string> ClientMethods = FrozenSet.ToFrozenSet(
		[
			LspMethodNames.Configuration,
			LspMethodNames.WorkspaceFolders,
			LspMethodNames.SemanticTokensRefresh,
			LspMethodNames.DiagnosticRefresh,
			LspMethodNames.InlayHintRefresh,
			LspMethodNames.CodeLensRefresh,
			LspMethodNames.InlineValueRefresh,
			LspMethodNames.RegisterCapability,
			LspMethodNames.UnregisterCapability,
			LspMethodNames.WorkDoneProgressCreate,
			LspMethodNames.PublishDiagnostics,
			LspMethodNames.LogMessage,
			LspMethodNames.LogTrace,
			LspMethodNames.ShowMessage,
			LspMethodNames.ShowMessageRequest,
			LspMethodNames.ApplyEdit,
			LspMethodNames.TelemetryEvent,
			LspMethodNames.ShowDocument,
			LspMethodNames.Progress,
			LspMethodNames.Hello,
		],

		StringComparer.Ordinal
	);

	/// <summary>
	/// Copies the handlers a host supplied and rejects a method name the client cannot give to a host.
	/// </summary>
	/// <param name="handlers">The handlers by method name.</param>
	/// <param name="parameterName">The name of the member being assigned, which an exception reports.</param>
	/// <returns>A frozen copy of <paramref name="handlers"/>.</returns>
	/// <exception cref="ArgumentException">
	/// A method name is empty or whitespace-only, starts with <c>rpc.</c>, is a method
	/// the client answers itself, or has a <see langword="null"/> handler.
	/// </exception>
	internal static IReadOnlyDictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>> Validate(
		IReadOnlyDictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>> handlers,
		string parameterName
	)
	{
		var copy = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>(StringComparer.Ordinal);

		foreach ((string method, Func<JsonElement, CancellationToken, Task<JsonElement?>> handlerAsync) in handlers)
		{
			if (string.IsNullOrWhiteSpace(method))
				throw new ArgumentException("A server message handler must name a method.", parameterName);

			if (method.StartsWith("rpc.", StringComparison.Ordinal))
				throw new ArgumentException($"The method '{method}' is reserved by JSON-RPC.", parameterName);

			if (ClientMethods.Contains(method))
			{
				throw new ArgumentException(
					$"The client answers '{method}' itself, and a host hook or the provider framework serves it.",
					parameterName
				);
			}

			if (handlerAsync is null)
				throw new ArgumentException($"The handler of '{method}' must not be null.", parameterName);

			copy[method] = handlerAsync;
		}

		return copy.ToFrozenDictionary(StringComparer.Ordinal);
	}
}

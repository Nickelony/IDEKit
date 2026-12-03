using System.Reflection;
using System.Text.Json;
using Nickelony.Lsp.Protocol;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Serves one server message by method name for the host
/// through <see cref="LanguageServerClientHooks.ServerMessageHandlers"/>.
/// </summary>
/// <remarks>
/// One instance binds one method name of one connection to the handler of the host. The handler answers a request
/// with its result, and the JSON-RPC instance drops the result of a notification, because the wire tells the instance
/// which one arrived and the handler of the host does not.
/// </remarks>
internal sealed class HostServerMessageTarget
{
	private static readonly MethodInfo s_handleMethod =
		typeof(HostServerMessageTarget).GetMethod(nameof(HandleAsync), BindingFlags.Instance | BindingFlags.NonPublic)
		?? throw new InvalidOperationException($"{nameof(HostServerMessageTarget)} has no {nameof(HandleAsync)} method.");

	private readonly string _method;
	private readonly Func<JsonElement, CancellationToken, Task<JsonElement?>> _handlerAsync;
	private readonly Func<long, bool> _canAcceptServerMessagesForGeneration;
	private readonly long _connectionGeneration;
	private readonly ILogger _logger;
	private readonly ClientLifetime _lifetime;
	private readonly CancellationToken _sessionEnded;

	private HostServerMessageTarget(
		string method,
		Func<JsonElement, CancellationToken, Task<JsonElement?>> handlerAsync,
		Func<long, bool> canAcceptServerMessagesForGeneration,
		long connectionGeneration,
		ILogger logger,
		ClientLifetime lifetime,
		CancellationToken sessionEnded
	)
	{
		_method = method;
		_handlerAsync = handlerAsync;
		_canAcceptServerMessagesForGeneration = canAcceptServerMessagesForGeneration;
		_connectionGeneration = connectionGeneration;
		_logger = logger;
		_lifetime = lifetime;
		_sessionEnded = sessionEnded;
	}

	/// <summary>Registers every handler of the hooks on the JSON-RPC instance of one connection.</summary>
	/// <param name="jsonRpc">The JSON-RPC instance, which has not started listening.</param>
	/// <param name="hooks">The host hooks.</param>
	/// <param name="canAcceptServerMessagesForGeneration">
	/// Reports whether the connection generation still accepts server messages.
	/// </param>
	/// <param name="connectionGeneration">The generation of the connection.</param>
	/// <param name="logger">The logger of the client.</param>
	/// <param name="lifetime">The lifetime of the client, whose token the disposal of the client cancels.</param>
	/// <param name="sessionEnded">A token that is canceled when the session of the connection ends.</param>
	internal static void Register(
		JsonRpc jsonRpc,
		LanguageServerClientHooks hooks,
		Func<long, bool> canAcceptServerMessagesForGeneration,
		long connectionGeneration,
		ILogger logger,
		ClientLifetime lifetime,
		CancellationToken sessionEnded
	)
	{
		if (hooks.ServerMessageHandlers is not { } handlers)
			return;

		foreach ((string method, Func<JsonElement, CancellationToken, Task<JsonElement?>> handlerAsync) in handlers)
		{
			var target = new HostServerMessageTarget(
				method,
				handlerAsync,
				canAcceptServerMessagesForGeneration,
				connectionGeneration,
				logger,
				lifetime,
				sessionEnded
			);

			jsonRpc.AddLocalRpcMethod(s_handleMethod, target, new JsonRpcMethodAttribute(method) { UseSingleObjectParameterDeserialization = true });
		}
	}

	/// <summary>Hands the parameters of a server message to the handler of the host and returns its answer.</summary>
	/// <param name="parameters">
	/// The raw <c>params</c> of the message, or the default element when the message carries none.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that the server's cancellation of the request and the end of the session cancel.
	/// </param>
	/// <returns>
	/// The answer of the handler; <see langword="null"/> when the connection does not accept server messages.
	/// </returns>
	/// <exception cref="LocalRpcException">
	/// The handler threw, which the server hears as an internal error without the exception text.
	/// </exception>
	/// <remarks>
	/// The handler receives its own copy of the parameters, so it may keep them after it returns. A handler that throws
	/// is logged.
	/// </remarks>
	internal async Task<JsonElement?> HandleAsync(JsonElement parameters = default, CancellationToken cancellationToken = default)
	{
		if (!_canAcceptServerMessagesForGeneration(_connectionGeneration))
		{
			_logger.LogDebug(
				"Dropping server message '{Method}' from stale language server connection generation {Generation}.",
				_method,
				_connectionGeneration
			);

			return null;
		}

		using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token, _sessionEnded);

		try
		{
			JsonElement copy =
				parameters.ValueKind == JsonValueKind.Undefined ? JsonSerializer.SerializeToElement<object?>(null) : parameters.Clone();

			return await _handlerAsync(copy, linked.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (linked.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			// The server hears a fixed reason, so it learns nothing of the host; the log keeps the exception.
			_logger.LogWarning(
				exception,
				"The host handler for '{Method}' threw on connection generation {Generation}.",
				_method,
				_connectionGeneration
			);

			throw new LocalRpcException("The client failed to handle the message.") { ErrorCode = (int)JsonRpcErrorCode.InternalError };
		}
	}
}

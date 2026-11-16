using System.Collections.Concurrent;
using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Holds the subscribers of the partial results that the server streams in <c>$/progress</c> notifications,
/// one for each token.
/// </summary>
/// <remarks>
/// The connection delivers a notification while it reads the frame, before it reads the frame that follows,
/// so the handlers of a request have every partial result the server sent before its response when the response
/// completes the request. A handler therefore runs on the thread that reads the connection and returns promptly.
/// A handler that throws is logged, and a value that does not read as the type of the subscription is logged
/// and dropped.
/// </remarks>
internal sealed class PartialResultTracker
{
	private readonly ConcurrentDictionary<string, Subscription> _subscriptions = new(StringComparer.Ordinal);
	private readonly JsonSerializerOptions _serializerOptions;
	private readonly ILogger _logger;

	/// <param name="logger">The logger that receives the failures of handlers and the values that did not read.</param>
	internal PartialResultTracker(ILogger logger)
	{
		_logger = logger;
		_serializerOptions = LspSerialization.ForMessages(logger);
	}

	/// <summary>Subscribes a handler to the partial results of a token.</summary>
	/// <typeparam name="TResult">The type a partial result reads as.</typeparam>
	/// <param name="token">The token the request carried.</param>
	/// <param name="handler">Receives each partial result.</param>
	/// <returns>A handle whose disposal ends the subscription.</returns>
	/// <exception cref="InvalidOperationException">A subscription of the token is still active.</exception>
	internal IDisposable Subscribe<TResult>(string token, Action<TResult> handler)
	{
		var subscription = new Subscription(this, token, value => Deliver(token, value, handler));

		if (!_subscriptions.TryAdd(token, subscription))
			throw new InvalidOperationException($"The partial results of token '{token}' already have a subscriber.");

		return subscription;
	}

	/// <summary>Reports whether a subscription of the token is active.</summary>
	/// <param name="token">The token of a <c>$/progress</c> notification.</param>
	internal bool IsSubscribed(string token) => _subscriptions.ContainsKey(token);

	/// <summary>Hands a partial result to the subscriber of its token, if there is one.</summary>
	/// <param name="token">The token of the <c>$/progress</c> notification.</param>
	/// <param name="value">The value of the notification.</param>
	/// <returns>
	/// <see langword="true"/> when a subscriber took the value, so no other reading of the notification applies.
	/// </returns>
	internal bool TryDeliver(string token, JsonElement value)
	{
		if (!_subscriptions.TryGetValue(token, out Subscription? subscription))
			return false;

		subscription.Deliver(value);
		return true;
	}

	private void Deliver<TResult>(string token, JsonElement value, Action<TResult> handler)
	{
		TResult? result;

		try
		{
			result = value.Deserialize<TResult>(_serializerOptions);
		}
		catch (Exception exception)
		{
			// The value is read on the loop that reads the connection, so a type the serializer cannot build must not end the connection.
			_logger.LogWarning(
				exception,
				"Dropping a partial result of token '{Token}' because it does not read as {Type}.",
				token,
				typeof(TResult).Name
			);

			return;
		}

		if (result is null)
			return;

		CallbackContainment.TryRun(
			() => handler(result),
			exception => _logger.LogWarning(exception, "The handler of the partial results of token '{Token}' threw.", token)
		);
	}

	private sealed class Subscription(PartialResultTracker owner, string token, Action<JsonElement> deliver) : IDisposable
	{
		private int _isDisposed;

		internal void Deliver(JsonElement value)
		{
			if (Volatile.Read(ref _isDisposed) == 0)
				deliver(value);
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
				owner._subscriptions.TryRemove(new KeyValuePair<string, Subscription>(token, this));
		}
	}
}

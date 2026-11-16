using System.Collections.Concurrent;
using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Testing;

/// <summary>
/// Keeps the partial-result subscriptions of a client double and delivers the values a test streams, as the real
/// client does.
/// </summary>
/// <remarks>
/// A value is read with the message options of the protocol, so a handler receives the type the real
/// client would hand it. A delivery runs inline on the calling thread, as the real client runs a handler on the thread
/// that reads the server's messages.
/// </remarks>
internal sealed class FakePartialResults
{
	private readonly ConcurrentDictionary<string, Action<JsonElement>> _subscriptions = new(StringComparer.Ordinal);

	private readonly JsonSerializerOptions _serializerOptions = LspSerialization.ForMessages(
		Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance
	);

	/// <summary>The number of active subscriptions.</summary>
	public int SubscriptionCount => _subscriptions.Count;

	/// <summary>The tokens of the active subscriptions.</summary>
	public IReadOnlyCollection<string> Tokens => [.. _subscriptions.Keys];

	/// <summary>Subscribes a handler to the partial results of a token.</summary>
	public IDisposable Subscribe<TResult>(string token, Action<TResult> handler)
	{
		ArgumentNullException.ThrowIfNull(handler);

		void Deliver(JsonElement value)
		{
			if (value.Deserialize<TResult>(_serializerOptions) is { } result)
				handler(result);
		}

		if (!_subscriptions.TryAdd(token, Deliver))
			throw new InvalidOperationException($"The token '{token}' already has a subscriber.");

		return new Subscription(_subscriptions, token);
	}

	/// <summary>Streams one partial result to the subscriber of the token.</summary>
	/// <returns><see langword="true"/> when a subscriber took the value.</returns>
	public bool Stream(string token, JsonElement value)
	{
		if (!_subscriptions.TryGetValue(token, out Action<JsonElement>? deliver))
			return false;

		deliver(value);
		return true;
	}

	private sealed class Subscription(ConcurrentDictionary<string, Action<JsonElement>> subscriptions, string token) : IDisposable
	{
		public void Dispose() => subscriptions.TryRemove(token, out _);
	}
}

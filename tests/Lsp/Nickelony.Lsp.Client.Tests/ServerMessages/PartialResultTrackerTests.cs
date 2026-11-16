using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class PartialResultTrackerTests
{
	private static JsonElement Parse(string json)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.Clone();
	}

	private static string SymbolJson(string name) => "[{\"name\":\"" + name + "\",\"kind\":12,\"location\":{\"uri\":\"file:///work/a.test\"}}]";

	[TestMethod]
	public void TryDeliver_ReadsTheValueAsTheTypeOfTheSubscriptionAndCallsTheHandler()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		var subscribers = new PartialResultTracker(logger.CreateLogger<PartialResultTrackerTests>());
		var received = new List<string?>();

		using IDisposable subscription = subscribers.Subscribe<WorkspaceSymbolResponse>(
			"t",
			response => received.Add(response.Symbols.Single().Name)
		);

		Assert.IsTrue(subscribers.TryDeliver("t", Parse(SymbolJson("alpha"))));
		Assert.IsTrue(subscribers.TryDeliver("t", Parse(SymbolJson("beta"))));

		Assert.AreSequenceEqual(["alpha", "beta"], [.. received]);
	}

	[TestMethod]
	public void TryDeliver_ForATypeTheSerializerCannotBuild_LogsAndDropsTheValueInsteadOfThrowing()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		var subscribers = new PartialResultTracker(logger.CreateLogger<PartialResultTrackerTests>());
		int calls = 0;

		// The deserializer throws NotSupportedException for an interface, and the value is read on the loop that reads the connection.
		using IDisposable subscription = subscribers.Subscribe<IDisposable>("t", _ => calls++);

		Assert.IsTrue(subscribers.TryDeliver("t", Parse("{}")));
		Assert.AreEqual(0, calls);

		Assert.Contains(log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("does not read as"), logger.Logs);
	}

	[TestMethod]
	public void TryDeliver_ForATokenWithoutASubscriber_ReturnsFalse()
	{
		var subscribers = new PartialResultTracker(NullLogger.Instance);

		using IDisposable subscription = subscribers.Subscribe<WorkspaceSymbolResponse>("t", _ => { });

		Assert.IsFalse(subscribers.TryDeliver("other", Parse(SymbolJson("alpha"))));
	}

	[TestMethod]
	public void TryDeliver_AfterTheSubscriptionIsDisposed_ReturnsFalseAndCallsNothing()
	{
		var subscribers = new PartialResultTracker(NullLogger.Instance);
		int calls = 0;

		IDisposable subscription = subscribers.Subscribe<WorkspaceSymbolResponse>("t", _ => calls++);

		subscription.Dispose();
		subscription.Dispose();

		Assert.IsFalse(subscribers.TryDeliver("t", Parse(SymbolJson("alpha"))));
		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void Subscribe_ATokenThatIsSubscribed_ThrowsUntilTheSubscriptionIsDisposed()
	{
		var subscribers = new PartialResultTracker(NullLogger.Instance);

		IDisposable first = subscribers.Subscribe<WorkspaceSymbolResponse>("t", _ => { });

		Assert.ThrowsExactly<InvalidOperationException>(() => subscribers.Subscribe<WorkspaceSymbolResponse>("t", _ => { }));

		first.Dispose();

		subscribers.Subscribe<WorkspaceSymbolResponse>("t", _ => { }).Dispose();
	}

	[TestMethod]
	public void Dispose_OfAnEarlierSubscription_KeepsTheLaterSubscriptionOfTheSameToken()
	{
		var subscribers = new PartialResultTracker(NullLogger.Instance);
		int calls = 0;

		IDisposable first = subscribers.Subscribe<WorkspaceSymbolResponse>("t", _ => { });

		first.Dispose();

		using IDisposable second = subscribers.Subscribe<WorkspaceSymbolResponse>("t", _ => calls++);

		first.Dispose();

		Assert.IsTrue(subscribers.TryDeliver("t", Parse(SymbolJson("alpha"))));
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public void TryDeliver_AHandlerThatThrows_IsLoggedAndTheTokenStaysSubscribed()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		var subscribers = new PartialResultTracker(logger.CreateLogger<PartialResultTrackerTests>());

		int calls = 0;

		using IDisposable subscription = subscribers.Subscribe<WorkspaceSymbolResponse>(
			"t",

			_ =>
			{
				calls++;
				throw new InvalidOperationException("handler fault");
			}
		);

		Assert.IsTrue(subscribers.TryDeliver("t", Parse(SymbolJson("alpha"))));
		Assert.IsTrue(subscribers.TryDeliver("t", Parse(SymbolJson("beta"))));

		Assert.AreEqual(2, calls);

		Assert.Contains(
			static log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("handler fault", StringComparison.Ordinal),
			logger.Logs
		);
	}

	[TestMethod]
	public void TryDeliver_AValueThatDoesNotReadAsTheType_IsLoggedAndDropped()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		var subscribers = new PartialResultTracker(logger.CreateLogger<PartialResultTrackerTests>());

		int calls = 0;

		using IDisposable subscription = subscribers.Subscribe<int>("t", _ => calls++);

		Assert.IsTrue(subscribers.TryDeliver("t", Parse("\"not an array\"")));

		Assert.AreEqual(0, calls);
		Assert.Contains(static log => log.StartsWith("Warn|", StringComparison.Ordinal), logger.Logs);
	}
}

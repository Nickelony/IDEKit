using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the pull of the diagnostics of the whole workspace from a server that advertises them.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderWorkspaceDiagnosticsPullTests
{
	private const string Method = "workspace/diagnostic";

	private static readonly LanguageServerFeatureProviderOptions s_reporting = new() { ReportWorkspaceDiagnostics = true };

	private static string UriOf(string fileName) => new Uri(TestPaths.Script(fileName)).AbsoluteUri;

	private static object Item(string fileName, string kind, string? resultId, params string[] messages)
	{
		return new
		{
			uri = UriOf(fileName),
			version = (int?)null,
			kind,
			resultId,

			items = kind == "full"
				? messages
					.Select(message => new
					{
						range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 3 } },
						severity = 2,
						message,
						source = "test",
					})
					.ToArray()
				: null,
		};
	}

	private static JsonElement Report(params object[] items) => JsonSerializer.SerializeToElement(new { items });

	private static string PartialToken(JsonElement parameters) => parameters.GetProperty("partialResultToken").GetString()!;

	private static async Task StartAsync(LanguageServerFeatureProvider provider, FakeStatefulLanguageServerClient client)
	{
		// The server starts with the first document, and the pull starts when the provider becomes ready.
		provider.OpenDocument(TestDocumentUris.Of(TestPaths.Script("opened.test")), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task Pull_ReportsTheStreamedBatchesAndTheFinalAnswerOfAWorkspaceDiagnosticsServer()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		client.CustomRequestHandlers[Method] = (parameters, _) =>
		{
			Assert.IsTrue(client.PartialResults.Stream(PartialToken(parameters), Report(Item("streamed.test", "full", "r1", "From a batch."))));
			return Task.FromResult(Report(Item("final.test", "full", "r2", "From the answer.")));
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		await StartAsync(provider, client);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 2, TestPolling.DefaultTimeout));

		IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> listed = provider.GetWorkspaceDiagnostics();

		Assert.AreSequenceEqual(
			["From a batch.", "From the answer."],
			listed.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal).Select(pair => pair.Value[0].Message).Order(StringComparer.Ordinal)
		);

		JsonElement parameters = client.GetLastRequestParameters(Method);

		Assert.AreEqual(0, parameters.GetProperty("previousResultIds").GetArrayLength());
		Assert.IsFalse(string.IsNullOrEmpty(PartialToken(parameters)));
	}

	[TestMethod]
	public async Task Pull_ABatchWithAMalformedEntry_StillAppliesTheOtherEntries()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		client.CustomRequestHandlers[Method] = (parameters, _) =>
		{
			// A null entry, an entry that is no object and an entry without a uri sit beside the usable one.
			JsonElement batch = Report(null!, 5, new { kind = "full", items = Array.Empty<object>() }, Item("streamed.test", "full", "r1", "From a batch."));

			Assert.IsTrue(client.PartialResults.Stream(PartialToken(parameters), batch));
			return Task.FromResult(Report());
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		await StartAsync(provider, client);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));

		KeyValuePair<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> listed = Assert.ContainsSingle(provider.GetWorkspaceDiagnostics());

		Assert.EndsWith("streamed.test", listed.Key.ToString());
		Assert.AreEqual("From a batch.", listed.Value[0].Message);
	}

	[TestMethod]
	public async Task Pull_ByDefaultAndForAServerThatAdvertisesNone_SendsNoRequest()
	{
		foreach ((bool reports, bool advertises) in new[] { (false, true), (true, false) })
		{
			using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = advertises };
			client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(Report());

			using LanguageServerFeatureProvider provider = TestProviders.Create(
				[TestPaths.Root],
				client,

				LanguageServerFeatureProviderOptions.Default with
				{
					ReportWorkspaceDiagnostics = reports,
				}
			);

			await StartAsync(provider, client);
			await Task.Delay(200, TestContext.CancellationToken);

			Assert.AreEqual(0, client.GetSentMethodCount(Method));
		}
	}

	[TestMethod]
	public async Task Pull_LeavesAReportOfATrackedDocumentToItsOwnPull()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		client.CustomRequestHandlers[Method] = (_, _) =>
			Task.FromResult(Report(Item("opened.test", "full", "r1", "Tracked."), Item("other.test", "full", "r2", "Unopened.")));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		await StartAsync(provider, client);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));

		Assert.EndsWith("other.test", Assert.ContainsSingle(provider.GetWorkspaceDiagnostics()).Key.ToString());
	}

	[TestMethod]
	public async Task Pull_ASecondPullSendsTheResultIdsBackAndAnUnchangedReportKeepsTheDocument()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		int requests = 0;

		client.CustomRequestHandlers[Method] = (_, _) =>
			Task.FromResult(
				Interlocked.Increment(ref requests) == 1
					? Report(Item("other.test", "full", "r1", "Unopened."))
					: Report(Item("other.test", "unchanged", "r1"))
			);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		var updates = new List<WorkspaceDiagnosticsChangedEventArgs>();
		provider.WorkspaceDiagnosticsChanged += (_, eventArgs) => updates.Add(eventArgs);

		await StartAsync(provider, client);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));

		client.RaiseDiagnosticRefreshRequested();

		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 2, TestPolling.DefaultTimeout));

		JsonElement previous = Assert.ContainsSingle(
			client.GetLastRequestParameters(Method).GetProperty("previousResultIds").EnumerateArray().ToArray()
		);

		Assert.AreEqual(UriOf("other.test"), previous.GetProperty("uri").GetString());
		Assert.AreEqual("r1", previous.GetProperty("value").GetString());
		Assert.HasCount(1, provider.GetWorkspaceDiagnostics());
		Assert.HasCount(1, updates);
	}

	[TestMethod]
	public async Task Pull_ADocumentTheHostOpenedAndClosedReturnsWithItsNextFullReport()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		int requests = 0;

		client.CustomRequestHandlers[Method] = (parameters, _) =>
		{
			Interlocked.Increment(ref requests);
			bool sentId = parameters.GetProperty("previousResultIds").EnumerateArray().Any(entry => entry.GetProperty("value").GetString() == "r1");

			// A server answers unchanged for a result id that still describes the document.
			return Task.FromResult(sentId ? Report(Item("other.test", "unchanged", "r1")) : Report(Item("other.test", "full", "r1", "Unopened.")));
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		await StartAsync(provider, client);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));

		DocumentUri other = TestDocumentUris.Of(TestPaths.Script("other.test"));

		provider.OpenDocument(other, "x");
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 0, TestPolling.DefaultTimeout));

		provider.CloseDocument(other);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout));

		client.RaiseDiagnosticRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 2, TestPolling.DefaultTimeout));

		Assert.IsEmpty(client.GetLastRequestParameters(Method).GetProperty("previousResultIds").EnumerateArray().ToArray());
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task Pull_SendsNoResultIdForADocumentTheHostHoldsOpen()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };
		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(Report(Item("other.test", "full", "r1", "Reported.")));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		await StartAsync(provider, client);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));

		provider.OpenDocument(TestDocumentUris.Of(TestPaths.Script("other.test")), "x");
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 0, TestPolling.DefaultTimeout));

		client.RaiseDiagnosticRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 2, TestPolling.DefaultTimeout));
		await Task.Delay(200, TestContext.CancellationToken);

		Assert.IsEmpty(client.GetLastRequestParameters(Method).GetProperty("previousResultIds").EnumerateArray().ToArray());
		Assert.IsEmpty(provider.GetWorkspaceDiagnostics());
	}

	[TestMethod]
	public async Task Pull_AsksAgainAfterEachAnswerOnceTheDelayHasPassed()
	{
		var time = new FakeTimeProvider();
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		int requests = 0;

		client.CustomRequestHandlers[Method] = (_, _) =>
		{
			int number = Interlocked.Increment(ref requests);
			return Task.FromResult(Report(Item("other.test", "full", $"r{number}", number == 1 ? "First." : "Second.")));
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			options: s_reporting,
			timeProvider: time
		);

		await StartAsync(provider, client);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => time.ArmedTimerCount > 0, TestPolling.DefaultTimeout));

		time.Advance(TimeSpan.FromSeconds(1.5));
		await Task.Delay(200, TestContext.CancellationToken);

		Assert.AreEqual(1, client.GetSentMethodCount(Method));

		time.Advance(TimeSpan.FromSeconds(0.5));
		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 2, TestPolling.DefaultTimeout));

		JsonElement previous = Assert.ContainsSingle(
			client.GetLastRequestParameters(Method).GetProperty("previousResultIds").EnumerateArray().ToArray()
		);

		Assert.AreEqual("r1", previous.GetProperty("value").GetString());

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() => provider.GetWorkspaceDiagnostics().Values.Single()[0].Message == "Second.",
				TestPolling.DefaultTimeout
			)
		);
	}

	[TestMethod]
	public async Task Pull_AfterAFailureAsksAgainAndStopsAfterFiveFailuresInARow()
	{
		var time = new FakeTimeProvider();
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		client.CustomRequestHandlers[Method] = (_, _) => throw new LanguageServerResponseErrorException(-32603, "The server failed.", null);

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			options: s_reporting,
			timeProvider: time
		);

		await StartAsync(provider, client);

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() =>
				{
					time.Advance(TimeSpan.FromSeconds(2));
					return client.GetSentMethodCount(Method) >= 5;
				},

				TestPolling.DefaultTimeout
			)
		);

		await provider.WaitForBackgroundTasksAsync();

		time.Advance(TimeSpan.FromSeconds(10));
		await Task.Delay(200, TestContext.CancellationToken);

		Assert.AreEqual(5, client.GetSentMethodCount(Method));

		// A refresh starts a new run of attempts.
		client.RaiseDiagnosticRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 6, TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task Pull_AsksNoMoreOnceTheProviderIsDisposed()
	{
		var time = new FakeTimeProvider();
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		client.CustomRequestHandlers[Method] = (_, _) => Task.FromResult(Report());

		LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			options: s_reporting,
			timeProvider: time
		);

		await StartAsync(provider, client);

		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => time.ArmedTimerCount > 0, TestPolling.DefaultTimeout));

		provider.Dispose();

		time.Advance(TimeSpan.FromSeconds(10));
		await Task.Delay(200, TestContext.CancellationToken);

		Assert.AreEqual(1, client.GetSentMethodCount(Method));
	}

	[TestMethod]
	public async Task Pull_AfterARestartForgetsWhatTheEndedConnectionReportedAndSendsItsResultIdsToNoOne()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		int requests = 0;

		// The restarted server reports nothing for the file.
		client.CustomRequestHandlers[Method] = (_, _) =>
			Task.FromResult(
				Interlocked.Increment(ref requests) == 1 ? Report(Item("other.test", "full", "r1", "From the ended connection.")) : Report()
			);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		var updates = new List<WorkspaceDiagnosticsChangedEventArgs>();
		provider.WorkspaceDiagnosticsChanged += (_, eventArgs) => updates.Add(eventArgs);

		await StartAsync(provider, client);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 1, TestPolling.DefaultTimeout));

		long endedGeneration = client.ConnectionGeneration;
		client.RaiseConnectionUnavailable(endedGeneration);

		// The next request starts the new connection and replays the tracked document.
		await provider.GetHoverAsync(
			filePath: TestPaths.Script("opened.test"),
			documentText: "local value = 1",
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsGreaterThan(endedGeneration, client.ConnectionGeneration);
		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 2, TestPolling.DefaultTimeout));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetWorkspaceDiagnostics().Count == 0, TestPolling.DefaultTimeout));

		Assert.IsEmpty(client.GetLastRequestParameters(Method).GetProperty("previousResultIds").EnumerateArray().ToArray());
		Assert.IsEmpty(updates[^1].Diagnostics);
		Assert.EndsWith("other.test", updates[^1].DocumentUri.ToString());
	}

	[TestMethod]
	public async Task Pull_IsCanceledWhenTheProviderIsDisposed()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsWorkspaceDiagnostics = true };

		var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		client.CustomRequestHandlers[Method] = async (_, cancellationToken) =>
		{
			try
			{
				await Task.Delay(Timeout.Infinite, cancellationToken);
			}
			catch (OperationCanceledException)
			{
				canceled.TrySetResult();
				throw;
			}

			return default;
		};

		LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_reporting);

		await StartAsync(provider, client);
		Assert.IsTrue(await client.WaitForMethodCountAsync(Method, 1, TestPolling.DefaultTimeout));

		provider.Dispose();

		Assert.AreSame(canceled.Task, await Task.WhenAny(canceled.Task, Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken)));
	}

	public required TestContext TestContext { get; set; }
}

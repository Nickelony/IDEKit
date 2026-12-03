using System.Collections.Concurrent;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the pull side of the diagnostics source directly: result-id threading, the mapping hand-off
/// and the capability gate.
/// </summary>
[TestClass]
public sealed class DiagnosticsPullCoordinatorTests
{
	private const string DocumentDiagnosticMethod = "textDocument/diagnostic";

	public required TestContext TestContext { get; set; }

	private sealed class TestHost : IDisposable
	{
		internal TestHost(
			bool supportsPullDiagnostics = true,
			Func<IReadOnlyList<Diagnostic>?>? mapped = null,
			Action<PublishDiagnosticsParams>? stored = null,
			long? hostVersion = null
		)
		{
			Client = new FakeLanguageServerClient { SupportsPullDiagnostics = supportsPullDiagnostics };
			Client.SendRequestHandler = static (_, _, _) => Task.FromResult<object?>(null);

			(ProviderContext context, RequestRunner runner) = TestProviderContext.CreateWithRunner(Client);

			Context = context;
			Path = TestPaths.Script("pull.lua");

			Context.Documents.Synchronize(filePath: Path, content: "local a = 1", leases: DocumentLeaseKinds.Open, hostVersion: hostVersion);
			Document = Context.Documents.GetDocumentSnapshot(Path) ?? throw new InvalidOperationException("The document should be tracked.");

			Coordinator = new DiagnosticsPullCoordinator(
				Context,
				requestRunner: runner,
				scheduler: new DocumentOperationScheduler(),

				mapAndStore: (parameters, _) =>
				{
					stored?.Invoke(parameters);
					return (mapped ?? (static () => []))();
				},

				raiseChanged: (path, _, version) => Raised.Add((path, version)),
				reportUntracked: static (_, _) => { }
			);
		}

		internal FakeLanguageServerClient Client { get; }

		internal ProviderContext Context { get; }

		internal string Path { get; }

		internal MirroredDocumentSnapshot Document { get; }

		internal DiagnosticsPullCoordinator Coordinator { get; }

		internal List<(DocumentUri Path, long? Version)> Raised { get; } = [];

		internal async Task<JsonElement> PullAsync(int expectedRequestCount)
		{
			Coordinator.Trigger(Document);

			Assert.IsTrue(await Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, expectedRequestCount, TestPolling.DefaultTimeout));

			return Client.GetLastRequestParameters(DocumentDiagnosticMethod);
		}

		public void Dispose() => Client.Dispose();
	}

	private static DocumentDiagnosticReportPayload FullReport(string? resultId, params DiagnosticPayload[] items) =>
		new(DocumentDiagnosticReportPayload.FullKind, resultId, items);

	private static DiagnosticPayload Diagnostic(string message)
	{
		return new(
			Range: new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)),
			Severity: Protocol.DiagnosticSeverity.Error,
			message,
			Source: null,
			Code: null
		);
	}

	[TestMethod]
	public async Task Trigger_WithoutAPriorReport_SendsNoPreviousResultId()
	{
		using var fixture = new TestHost();

		JsonElement parameters = await fixture.PullAsync(expectedRequestCount: 1);

		Assert.IsFalse(parameters.TryGetProperty("previousResultId", out _));
	}

	[TestMethod]
	public async Task ApplyReportCore_FullReport_ThreadsItsResultIdIntoTheNextPullAndRaisesTheUpdate()
	{
		using var fixture = new TestHost();

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1"));

		Assert.AreSequenceEqual(
			[DocumentUri.FromLocalPath(fixture.Path).ToString()],
			[.. fixture.Raised.Select(static raised => raised.Path.ToString())]
		);

		JsonElement parameters = await fixture.PullAsync(expectedRequestCount: 1);

		Assert.AreEqual("r1", parameters.GetProperty("previousResultId").GetString());
	}

	[TestMethod]
	public void ApplyReportCore_ForADocumentWithAHostId_RaisesTheUpdateUnderThatId()
	{
		using var fixture = new TestHost();

		var document = new MirroredDocumentSnapshot(
			documentUri: fixture.Document.DocumentUri,
			content: fixture.Document.Content,
			version: fixture.Document.Version,
			hostDocumentUri: TestDocumentUris.Of("host-id")
		);

		fixture.Coordinator.ApplyReportCore(document, FullReport("r1"));

		Assert.AreSequenceEqual([TestDocumentUris.Of("host-id")], [.. fixture.Raised.Select(static raised => raised.Path)]);
	}

	[TestMethod]
	public void ApplyReportCore_RaisesTheUpdateWithTheNumberTheHostGaveTheTextItPulledFor()
	{
		using var fixture = new TestHost(hostVersion: 41);

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1"));

		Assert.AreEqual(41L, Assert.ContainsSingle(fixture.Raised).Version);
	}

	[TestMethod]
	public void ApplyReportCore_ForATextTheHostNumberedNone_RaisesTheUpdateWithoutAVersion()
	{
		using var fixture = new TestHost();

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1"));

		Assert.IsNull(Assert.ContainsSingle(fixture.Raised).Version);
	}

	[TestMethod]
	public async Task ApplyReportCore_AReportWithoutAResultId_KeepsTheLastThreadedId()
	{
		using var fixture = new TestHost();

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1"));
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport(resultId: null));

		JsonElement parameters = await fixture.PullAsync(expectedRequestCount: 1);

		Assert.AreEqual("r1", parameters.GetProperty("previousResultId").GetString());
	}

	[TestMethod]
	public async Task ApplyReportCore_WhenTheMappingDropsThePayload_ThreadsNoIdAndRaisesNothing()
	{
		using var fixture = new TestHost(mapped: static () => null);

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r-dropped"));

		Assert.IsEmpty(fixture.Raised);

		JsonElement parameters = await fixture.PullAsync(expectedRequestCount: 1);

		Assert.IsFalse(parameters.TryGetProperty("previousResultId", out _));
	}

	[TestMethod]
	public async Task Cancel_DropsTheResultIdOfThatDocumentOnly()
	{
		using var fixture = new TestHost();

		string otherPath = TestPaths.Script("other.lua");
		fixture.Context.Documents.Synchronize(otherPath, "local b = 1", leases: DocumentLeaseKinds.Open);

		MirroredDocumentSnapshot other =
			fixture.Context.Documents.GetDocumentSnapshot(otherPath) ?? throw new InvalidOperationException("The document should be tracked.");

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1"));
		fixture.Coordinator.ApplyReportCore(other, FullReport("r-other"));

		fixture.Coordinator.Cancel(fixture.Document.DocumentUri);

		Assert.IsFalse((await fixture.PullAsync(expectedRequestCount: 1)).TryGetProperty("previousResultId", out _));

		fixture.Coordinator.Trigger(other);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 2, TestPolling.DefaultTimeout));

		Assert.AreEqual("r-other", fixture.Client.GetLastRequestParameters(DocumentDiagnosticMethod).GetProperty("previousResultId").GetString());
	}

	[TestMethod]
	public async Task CancelAll_ClosesAdmission_SoNoLaterPullIsSent()
	{
		using var fixture = new TestHost();

		fixture.Coordinator.CancelAll();
		fixture.Coordinator.Trigger(fixture.Document);

		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, fixture.Client.GetSentMethodCount(DocumentDiagnosticMethod));
	}

	[TestMethod]
	public async Task Trigger_WithSeveralDiagnosticSources_PullsEachByItsIdentifierAndThreadsItsOwnResultId()
	{
		using var fixture = new TestHost();
		fixture.Client.PullDiagnosticIdentifiers = ["document", "project"];

		var received = new ConcurrentQueue<DocumentDiagnosticParams>();

		fixture.Client.SendRequestHandler = (_, parameters, _) =>
		{
			var request = (DocumentDiagnosticParams)parameters;
			received.Enqueue(request);

			return Task.FromResult<object?>(FullReport($"r-{request.Identifier}"));
		};

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 2, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreSequenceEqual(["document", "project"], [.. received.Select(static request => request.Identifier).Order()]);
		Assert.IsTrue(received.All(static request => request.PreviousResultId is null));

		received.Clear();
		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 4, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.IsTrue(received.All(static request => request.PreviousResultId == $"r-{request.Identifier}"));
	}

	[TestMethod]
	public async Task Trigger_WhenOneSourceIsRejected_PullsOnlyThatSourceAgain()
	{
		using var fixture = new TestHost();
		fixture.Client.PullDiagnosticIdentifiers = ["document", "project"];

		var received = new ConcurrentQueue<string?>();
		int projectAttempts = 0;

		fixture.Client.SendRequestHandler = (_, parameters, _) =>
		{
			string? identifier = ((DocumentDiagnosticParams)parameters).Identifier;
			received.Enqueue(identifier);

			// The server drops the first request of the project source, as it does when a workspace file changes.
			if (identifier == "project" && Interlocked.Increment(ref projectAttempts) == 1)
				throw new LanguageServerResponseErrorException(-32801, "Content modified.", innerException: null);

			return Task.FromResult<object?>(FullReport($"r-{identifier}"));
		};

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 3, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreSequenceEqual(["document", "project", "project"], [.. received.Order()]);
	}

	[TestMethod]
	public async Task Trigger_WhenTheServerAnswersNull_DoesNotPullAgain()
	{
		using var fixture = new TestHost();

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 1, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		// The first retry would follow after the shortest wait of the coordinator, so a little longer shows that none is coming.
		await Task.Delay(PerDocumentRequestCoordinator.RetryDelays[0] * 3, TestContext.CancellationToken);
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreEqual(1, fixture.Client.GetSentMethodCount(DocumentDiagnosticMethod));
	}

	[TestMethod]
	public async Task Trigger_AfterTheConnectionWasReplaced_SendsNoResultIdOfTheEarlierSession()
	{
		using var fixture = new TestHost();

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1"));

		JsonElement sameSession = await fixture.PullAsync(expectedRequestCount: 1);
		Assert.AreEqual("r1", sameSession.GetProperty("previousResultId").GetString());

		fixture.Client.ConnectionGeneration++;

		JsonElement newSession = await fixture.PullAsync(expectedRequestCount: 2);
		Assert.IsFalse(newSession.TryGetProperty("previousResultId", out _), "A result id belongs to the session that issued it.");
	}

	[TestMethod]
	public async Task Trigger_WhenTheRunnerRepeatsThePullOnANewSession_SendsNoResultIdOfTheEndedSession()
	{
		using var fixture = new TestHost();

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1"));

		var sent = new List<string?>();

		fixture.Client.SendRequestHandler = (_, parameters, _) =>
		{
			sent.Add(((DocumentDiagnosticParams)parameters).PreviousResultId);

			// The session ends under the first attempt, so the runner repeats the request on the session that replaced it.
			if (sent.Count == 1)
			{
				fixture.Client.ConnectionGeneration++;
				throw new LanguageServerConnectionSupersededException();
			}

			return Task.FromResult<object?>(FullReport("r2"));
		};

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 2, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreSequenceEqual(["r1", null], sent);
	}

	[TestMethod]
	public async Task Trigger_WhenTheServerStopsRegisteringASourceAndTheOtherAnswersUnchanged_ShowsOnlyTheRemainingSource()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		fixture.Client.PullDiagnosticIdentifiers = ["document", "project"];

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("a", Diagnostic("from document")), "document");
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("b", Diagnostic("from project")), "project");

		fixture.Client.PullDiagnosticIdentifiers = ["document"];

		fixture.Client.SendRequestHandler = static (_, _, _) =>
			Task.FromResult<object?>(new DocumentDiagnosticReportPayload(DocumentDiagnosticReportPayload.UnchangedKind, "a", null));

		int raisedBefore = fixture.Raised.Count;

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 1, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreSequenceEqual(["from document"], [.. stored[^1].Diagnostics!.Select(static item => item.Message)]);
		Assert.AreEqual(raisedBefore + 1, fixture.Raised.Count, "The host is told that the dropped source's diagnostics are gone.");
	}

	[TestMethod]
	public async Task Trigger_WhenTheServerStopsRegisteringTheOnlySourceThatReported_ShowsNoDiagnostics()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		fixture.Client.PullDiagnosticIdentifiers = ["document", "project"];

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("b", Diagnostic("from project")), "project");

		fixture.Client.PullDiagnosticIdentifiers = ["document"];

		fixture.Client.SendRequestHandler = static (_, _, _) =>
			Task.FromResult<object?>(new DocumentDiagnosticReportPayload(DocumentDiagnosticReportPayload.UnchangedKind, "a", null));

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 1, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.IsEmpty(stored[^1].Diagnostics!);
	}

	[TestMethod]
	public void ApplyReportCore_AfterTheConnectionWasReplaced_DropsTheItemsOfTheEarlierSession()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		fixture.Client.PullDiagnosticIdentifiers = ["document", "project"];

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("a", Diagnostic("from document")), "document");
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("b", Diagnostic("from project")), "project");

		Assert.HasCount(2, stored[^1].Diagnostics!);

		fixture.Client.ConnectionGeneration++;
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("c", Diagnostic("new document")), "document");

		Assert.AreSequenceEqual(["new document"], [.. stored[^1].Diagnostics!.Select(static item => item.Message)]);
	}

	[TestMethod]
	public async Task Trigger_WhenTheServerNoLongerRegistersASource_DropsItsItemsFromTheMergedReport()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		fixture.Client.PullDiagnosticIdentifiers = ["document", "project"];

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("a", Diagnostic("from document")), "document");
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("b", Diagnostic("from project")), "project");

		fixture.Client.PullDiagnosticIdentifiers = ["document"];
		fixture.Client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(FullReport("a2", Diagnostic("document again")));

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 1, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreSequenceEqual(["document again"], [.. stored[^1].Diagnostics!.Select(static item => item.Message)]);
	}

	[TestMethod]
	public async Task ApplyReportCore_OfASourceTheServerStoppedRegistering_IsDroppedWhileItsPullWasApplying()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		fixture.Client.PullDiagnosticIdentifiers = ["document", "project"];

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("a", Diagnostic("from document")), "document");
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("b", Diagnostic("from project")), "project");

		fixture.Client.PullDiagnosticIdentifiers = ["document"];

		fixture.Client.SendRequestHandler = static (_, _, _) =>
			Task.FromResult<object?>(new DocumentDiagnosticReportPayload(DocumentDiagnosticReportPayload.UnchangedKind, "a", null));

		fixture.Coordinator.Trigger(fixture.Document);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(DocumentDiagnosticMethod, 1, TestPolling.DefaultTimeout));
		await fixture.Context.WaitForBackgroundTasksAsync();

		int storedBefore = stored.Count;
		int raisedBefore = fixture.Raised.Count;

		// A pull of the dropped source that was already applying when the newer pull began reaches the coordinator now.
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("b2", Diagnostic("from project, late")), "project");

		Assert.AreEqual(storedBefore, stored.Count, "The dropped source stores nothing.");
		Assert.AreEqual(raisedBefore, fixture.Raised.Count, "The host is not told of diagnostics the server no longer owns.");
		Assert.AreSequenceEqual(["from document"], [.. stored[^1].Diagnostics!.Select(static item => item.Message)]);
	}

	[TestMethod]
	public async Task Trigger_WithASourceThatStatesNoIdentifier_SendsNoIdentifier()
	{
		using var fixture = new TestHost();
		fixture.Client.PullDiagnosticIdentifiers = [null];

		JsonElement parameters = await fixture.PullAsync(expectedRequestCount: 1);

		Assert.IsFalse(parameters.TryGetProperty("identifier", out _));
	}

	[TestMethod]
	public void ApplyReportCore_FromSeveralSources_StoresTheDiagnosticsOfAllOfThemAndKeepsTheirOrder()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		DiagnosticPayload fromDocument = Diagnostic("from the document");
		DiagnosticPayload fromProject = Diagnostic("from the project");
		DiagnosticPayload fromDocumentAgain = Diagnostic("from the document, again");

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1", fromDocument), "document");
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r2", fromProject), "project");
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r3", fromDocumentAgain), "document");

		Assert.AreSequenceEqual([fromDocument], stored[0].Diagnostics!);
		Assert.AreSequenceEqual([fromDocument, fromProject], stored[1].Diagnostics!);
		Assert.AreSequenceEqual([fromDocumentAgain, fromProject], stored[2].Diagnostics!);
	}

	[TestMethod]
	public void ApplyReportCore_AnUnchangedReportOfOneSource_KeepsTheDiagnosticsOfTheOthers()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		DiagnosticPayload fromProject = Diagnostic("from the project");

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1", fromProject), "project");

		fixture.Coordinator.ApplyReportCore(
			fixture.Document,
			new DocumentDiagnosticReportPayload(DocumentDiagnosticReportPayload.UnchangedKind, "r2", null),
			"document"
		);

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r3", Diagnostic("from the document")), "document");

		Assert.HasCount(2, stored);
		Assert.AreSequenceEqual([fromProject], stored[0].Diagnostics!);
		Assert.HasCount(2, stored[1].Diagnostics!);
	}

	[TestMethod]
	public async Task Cancel_DropsTheDiagnosticsOfEverySourceOfThatDocument()
	{
		var stored = new List<PublishDiagnosticsParams>();
		using var fixture = new TestHost(stored: stored.Add);

		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r1", Diagnostic("from the project")), "project");
		fixture.Coordinator.Cancel(fixture.Document.DocumentUri);
		fixture.Coordinator.ApplyReportCore(fixture.Document, FullReport("r2", Diagnostic("from the document")), "document");

		Assert.HasCount(1, stored[1].Diagnostics!);
		Assert.IsFalse((await fixture.PullAsync(expectedRequestCount: 1)).TryGetProperty("previousResultId", out _));
	}

	[TestMethod]
	public async Task Trigger_WithAServerThatDoesNotPull_SendsNothing()
	{
		using var fixture = new TestHost(supportsPullDiagnostics: false);

		fixture.Coordinator.Trigger(fixture.Document);
		fixture.Coordinator.RequestRefresh();

		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, fixture.Client.GetSentMethodCount(DocumentDiagnosticMethod));
	}
}

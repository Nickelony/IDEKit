using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the delta refresh of the whole document and the range request for the part a reader sees.</summary>
[TestClass]
public sealed class SemanticTokensDeltaAndRangeTests
{
	private const string Content = "local a = 1";

	private static readonly TimeSpan s_waitTimeout = TimeSpan.FromSeconds(5);

	private sealed class Scenario : IDisposable
	{
		private readonly object _syncRoot = new();

		internal Scenario(bool delta = true, bool range = true)
		{
			Client = new FakeLanguageServerClient
			{
				ConnectionGeneration = 1,
				SupportsSemanticTokensFull = true,
				SupportsSemanticTokensDelta = delta,
				SupportsSemanticTokensRange = range,
				SemanticTokenTypes = ["keyword", "variable"],
				SendRequestHandler = Answer,
			};

			Host = new SynchronizerTestHost(Client);
			Source = new SemanticTokensSource(context: Host.Context, requestRunner: Host.Runner, scheduler: Host.Scheduler, events: Host.Events);

			Source.SemanticTokensUpdated += (_, eventArgs) =>
			{
				lock (_syncRoot)
					Raised.Add(eventArgs);
			};
		}

		internal FakeLanguageServerClient Client { get; }

		internal SynchronizerTestHost Host { get; }

		internal SemanticTokensSource Source { get; }

		internal List<SemanticTokensUpdatedEventArgs> Raised { get; } = [];

		internal List<object> Requests { get; } = [];

		internal Func<object, object?> OnFull { get; set; } = static _ => new SemanticTokensResponse([0, 0, 5, 0, 0]) { ResultId = "r1" };

		internal Func<object, object?> OnDelta { get; set; } = static _ => null;

		internal Func<object, object?> OnRange { get; set; } = static _ => new SemanticTokensResponse([0, 0, 5, 0, 0]);

		internal int RaisedCount
		{
			get
			{
				lock (_syncRoot)
					return Raised.Count;
			}
		}

		internal async Task<MirroredDocumentSnapshot> OpenAsync(string name, long? hostVersion = null)
		{
			string filePath = TestPaths.Script(name);

			Host.Synchronizer.Open(filePath, Content, hostVersion);
			Assert.IsTrue(await Client.WaitForMethodCountAsync("textDocument/didOpen", 1, s_waitTimeout));

			return Host.Documents.GetDocumentSnapshot(filePath) ?? throw new InvalidOperationException("The opened document should be tracked.");
		}

		internal async Task RefreshAsync(MirroredDocumentSnapshot document)
		{
			int before = RaisedCount;

			Source.Trigger(document);
			Assert.IsTrue(await TestPolling.ForConditionAsync(() => RaisedCount > before, s_waitTimeout));
		}

		internal int Count(string method) => Requests.Count(request => RequestName(request) == method);

		internal static string RequestName(object request)
		{
			return request switch
			{
				SemanticTokensParams => LspMethodNames.SemanticTokensFull,
				SemanticTokensDeltaParams => LspMethodNames.SemanticTokensFullDelta,
				SemanticTokensRangeParams => LspMethodNames.SemanticTokensRange,
				_ => string.Empty,
			};
		}

		private Task<object?> Answer(string method, object parameters, CancellationToken cancellationToken)
		{
			lock (_syncRoot)
				Requests.Add(parameters);

			return Task.FromResult(
				method switch
				{
					LspMethodNames.SemanticTokensFull => OnFull(parameters),
					LspMethodNames.SemanticTokensFullDelta => OnDelta(parameters),
					LspMethodNames.SemanticTokensRange => OnRange(parameters),
					_ => null,
				}
			);
		}

		public void Dispose()
		{
			Host.Dispose();
			Client.Dispose();
		}
	}

	[TestMethod]
	public async Task Refresh_AfterAFullResultWithAnId_AsksForADeltaAndAppliesItsEdits()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		scenario.OnDelta = static _ => new SemanticTokensDeltaResponse(
			"r2",
			Data: null,
			[new SemanticTokensEditPayload(Start: 5, DeleteCount: 0, [0, 6, 1, 1, 0])]
		);

		await scenario.RefreshAsync(document);
		await scenario.RefreshAsync(document);

		var delta = (SemanticTokensDeltaParams)scenario.Requests.Single(static request => request is SemanticTokensDeltaParams);

		Assert.AreEqual("r1", delta.PreviousResultId);
		Assert.AreEqual(1, scenario.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreSequenceEqual(["keyword", "variable"], [.. scenario.Raised[1].SemanticTokens.Select(static token => token.Type)]);
	}

	[TestMethod]
	public async Task Refresh_ThreadsTheResultIdOfEachDeltaIntoTheNextRequest()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		scenario.OnDelta = static _ => new SemanticTokensDeltaResponse("r-next", Data: null, Edits: []);

		await scenario.RefreshAsync(document);
		await scenario.RefreshAsync(document);
		await scenario.RefreshAsync(document);

		string[] previous = [.. scenario.Requests.OfType<SemanticTokensDeltaParams>().Select(static request => request.PreviousResultId)];

		Assert.AreSequenceEqual(["r1", "r-next"], previous);
	}

	[TestMethod]
	public async Task Refresh_WhenTheServerAnswersADeltaWithANewStream_ReplacesTheStream()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		scenario.OnDelta = static _ => new SemanticTokensDeltaResponse("r2", Data: [0, 6, 1, 1, 0], Edits: null);

		await scenario.RefreshAsync(document);
		await scenario.RefreshAsync(document);

		SemanticToken token = Assert.ContainsSingle(scenario.Raised[1].SemanticTokens);

		Assert.AreEqual("variable", token.Type);
	}

	[TestMethod]
	public async Task Refresh_WhenTheEditsDoNotFitTheStoredStream_DropsItAndAsksForTheFullSetNext()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		scenario.OnDelta = static _ => new SemanticTokensDeltaResponse(
			"r2",
			Data: null,
			[new SemanticTokensEditPayload(Start: 500, DeleteCount: 1, Data: null)]
		);

		await scenario.RefreshAsync(document);

		Assert.AreEqual(1, scenario.Count(LspMethodNames.SemanticTokensFull));

		scenario.Source.Trigger(document);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => scenario.Count(LspMethodNames.SemanticTokensFullDelta) >= 1, s_waitTimeout));

		// The failed delta cleared the stored stream, so the next refresh falls back to a full request.
		await scenario.RefreshAsync(document);

		Assert.IsGreaterThanOrEqualTo(2, scenario.Count(LspMethodNames.SemanticTokensFull));
	}

	[TestMethod]
	public async Task Refresh_WhenTheLegendChangesUnderADelta_AsksForTheFullSetAgainInsteadOfMergingIntoTheOldStream()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.RefreshAsync(document);

		// The first delta is answered after the server changed its legend on the same connection, so the stored stream no longer decodes.
		int deltas = 0;

		scenario.OnDelta = _ =>
		{
			if (Interlocked.Increment(ref deltas) == 1)
				scenario.Client.SemanticTokenTypes = ["variable", "keyword"];

			return new SemanticTokensDeltaResponse("r2", Data: null, [new SemanticTokensEditPayload(Start: 5, DeleteCount: 0, [0, 6, 1, 1, 0])]);
		};

		await scenario.RefreshAsync(document);

		Assert.AreEqual(1, scenario.Count(LspMethodNames.SemanticTokensFullDelta), "The stream built under the old legend is not asked about again.");
		Assert.AreEqual(2, scenario.Count(LspMethodNames.SemanticTokensFull), "The retry asks for the full set under the new legend.");
	}

	[TestMethod]
	public async Task Refresh_OnAServerWithoutDeltas_AsksForTheFullSetEveryTime()
	{
		using var scenario = new Scenario(delta: false);
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.RefreshAsync(document);
		await scenario.RefreshAsync(document);

		Assert.AreEqual(2, scenario.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreEqual(0, scenario.Count(LspMethodNames.SemanticTokensFullDelta));
	}

	[TestMethod]
	public async Task Refresh_WhenTheFullResultCarriesNoId_AsksForTheFullSetNext()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		scenario.OnFull = static _ => new SemanticTokensResponse([0, 0, 5, 0, 0]);

		await scenario.RefreshAsync(document);
		await scenario.RefreshAsync(document);

		Assert.AreEqual(2, scenario.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreEqual(0, scenario.Count(LspMethodNames.SemanticTokensFullDelta));
	}

	[TestMethod]
	public async Task Refresh_AfterTheConnectionGenerationChanged_AsksForTheFullSetAgain()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.RefreshAsync(document);
		scenario.Client.ConnectionGeneration = 2;
		await scenario.RefreshAsync(document);

		Assert.AreEqual(2, scenario.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreEqual(0, scenario.Count(LspMethodNames.SemanticTokensFullDelta));
	}

	[TestMethod]
	public async Task Cancel_DropsTheStoredStream()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.RefreshAsync(document);
		scenario.Source.Cancel(document.DocumentUri);
		await scenario.RefreshAsync(document);

		Assert.AreEqual(2, scenario.Count(LspMethodNames.SemanticTokensFull));
	}

	[TestMethod]
	public void TryApplyEdits_AppliesOrderedEditsToThePreviousStream()
	{
		bool applied = SemanticTokensSource.TryApplyEdits(
			[1, 2, 3, 4, 5, 6],
			[new SemanticTokensEditPayload(1, 2, [9]), new SemanticTokensEditPayload(5, 1, [7, 8])],
			out int[] result
		);

		Assert.IsTrue(applied);
		Assert.AreSequenceEqual([1, 9, 4, 5, 7, 8], result);
	}

	[TestMethod]
	public void TryApplyEdits_SortsTheEditsByStartAndSupportsInsertionAndDeletion()
	{
		bool applied = SemanticTokensSource.TryApplyEdits(
			[1, 2, 3],
			[new SemanticTokensEditPayload(3, 0, [4]), new SemanticTokensEditPayload(0, 1, Data: null)],
			out int[] result
		);

		Assert.IsTrue(applied);
		Assert.AreSequenceEqual([2, 3, 4], result);
	}

	[TestMethod]
	public void TryApplyEdits_WithoutEdits_KeepsTheStream()
	{
		Assert.IsTrue(SemanticTokensSource.TryApplyEdits([1, 2, 3], [], out int[] result));
		Assert.AreSequenceEqual([1, 2, 3], result);
	}

	[TestMethod]
	public void TryApplyEdits_ForOverlappingOrOutOfRangeEdits_Fails()
	{
		Assert.IsFalse(
			SemanticTokensSource.TryApplyEdits(
				[1, 2, 3],
				[new SemanticTokensEditPayload(0, 2, Data: null), new SemanticTokensEditPayload(1, 1, Data: null)],
				out _
			)
		);

		Assert.IsFalse(SemanticTokensSource.TryApplyEdits([1, 2, 3], [new SemanticTokensEditPayload(2, 5, Data: null)], out _));
		Assert.IsFalse(SemanticTokensSource.TryApplyEdits([1, 2, 3], [new SemanticTokensEditPayload(4, 0, Data: null)], out _));
		Assert.IsFalse(SemanticTokensSource.TryApplyEdits([1, 2, 3], [new SemanticTokensEditPayload(0, -1, Data: null)], out _));
	}

	[TestMethod]
	public async Task RequestRangeAsync_SendsTheRangeStoresTheTokensAndAnnouncesThem()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua", hostVersion: 5);

		await scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 6,
			endOffset: 7,
			cancellationToken: CancellationToken.None
		);

		var request = (SemanticTokensRangeParams)Assert.ContainsSingle(scenario.Requests.OfType<SemanticTokensRangeParams>());

		Assert.AreEqual(new PositionPayload(0, 6), request.Range.Start);
		Assert.AreEqual(new PositionPayload(0, 7), request.Range.End);
		Assert.AreEqual(1, scenario.RaisedCount);
		Assert.AreEqual("keyword", Assert.ContainsSingle(scenario.Host.Documents.GetSemanticTokens(document.DocumentUri).Tokens).Type);
		Assert.AreEqual(5L, scenario.Raised[0].Version);
	}

	[TestMethod]
	public async Task RequestRangeAsync_WhenTheDocumentMovedOnBeforeTheAnswer_StoresTheSetAndStatesTheVersionOfTheTextItDescribes()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua", hostVersion: 10);
		var rangeGate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		scenario.Client.SendRequestHandler = (method, parameters, token) =>
		{
			lock (scenario.Requests)
				scenario.Requests.Add(parameters);

			return method switch
			{
				LspMethodNames.SemanticTokensRange => rangeGate.Task.WaitAsync(token),
				_ => Task.FromResult<object?>(null),
			};
		};

		Task request = scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => scenario.Count(LspMethodNames.SemanticTokensRange) == 1, s_waitTimeout));

		// The person typed, and the host published the new text before the server answered for the lines on show.
		scenario.Host.Synchronizer.Update(TestPaths.Script("a.lua"), "local a = 12", hostVersion: 11);
		Assert.IsTrue(await scenario.Client.WaitForMethodCountAsync("textDocument/didChange", 1, s_waitTimeout));

		rangeGate.SetResult(new SemanticTokensResponse([0, 0, 5, 0, 0]));
		await request;

		Assert.AreEqual(1, scenario.RaisedCount);
		Assert.AreEqual(10L, scenario.Raised[0].Version);
		Assert.AreEqual("keyword", Assert.ContainsSingle(scenario.Host.Documents.GetSemanticTokens(document.DocumentUri).Tokens).Type);
	}

	[TestMethod]
	public async Task RequestRangeAsync_ClampsOffsetsOutsideTheDocument()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: -5,
			endOffset: 500,
			cancellationToken: CancellationToken.None
		);

		SemanticTokensRangeParams request = scenario.Requests.OfType<SemanticTokensRangeParams>().Single();

		Assert.AreEqual(new PositionPayload(0, 0), request.Range.Start);
		Assert.AreEqual(new PositionPayload(0, Content.Length), request.Range.End);
	}

	[TestMethod]
	public async Task RequestRangeAsync_AfterTheFullResultOfTheSameVersion_SendsNothing()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.RefreshAsync(document);
		int raised = scenario.RaisedCount;

		await scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(raised, scenario.RaisedCount);
		Assert.AreEqual(0, scenario.Count(LspMethodNames.SemanticTokensRange));
	}

	[TestMethod]
	public async Task RequestRangeAsync_AfterTheFullResultOfAnEarlierText_SendsTheRange()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua", hostVersion: 5);

		await scenario.RefreshAsync(document);

		scenario.Host.Synchronizer.Update(TestPaths.Script("a.lua"), "local a = 12", hostVersion: 6);
		Assert.IsTrue(await scenario.Client.WaitForMethodCountAsync("textDocument/didChange", 1, s_waitTimeout));

		await scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(1, scenario.Count(LspMethodNames.SemanticTokensRange));
	}

	[TestMethod]
	public async Task RequestRangeAsync_BeforeTheFullResult_IsReplacedByIt()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		await scenario.RefreshAsync(document);

		Assert.AreEqual(2, scenario.RaisedCount);
		Assert.AreEqual(1, scenario.Host.Documents.GetSemanticTokens(document.DocumentUri).Tokens.Count);
	}

	[TestMethod]
	public async Task RequestRangeAsync_OnAServerWithoutRangeSupport_SendsNothing()
	{
		using var scenario = new Scenario(range: false);
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");

		await scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(0, scenario.Count(LspMethodNames.SemanticTokensRange));
		Assert.AreEqual(0, scenario.RaisedCount);
	}

	[TestMethod]
	public async Task RequestRangeAsync_ForADocumentTheProviderDoesNotTrack_SendsNothing()
	{
		using var scenario = new Scenario();

		await scenario.Source.RequestRangeAsync(
			documentUri: TestDocumentUris.Of(TestPaths.Script("untracked.lua")),
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(0, scenario.Count(LspMethodNames.SemanticTokensRange));
	}

	[TestMethod]
	public async Task RequestRangeAsync_DoesNotCancelTheRefreshOfTheWholeDocument()
	{
		using var scenario = new Scenario();
		MirroredDocumentSnapshot document = await scenario.OpenAsync("a.lua");
		var fullGate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		scenario.Client.SendRequestHandler = (method, parameters, token) =>
		{
			scenario.Requests.Add(parameters);

			return method switch
			{
				LspMethodNames.SemanticTokensFull => fullGate.Task.WaitAsync(token),
				_ => Task.FromResult<object?>(new SemanticTokensResponse([0, 0, 5, 0, 0])),
			};
		};

		scenario.Source.Trigger(document);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => scenario.Count(LspMethodNames.SemanticTokensFull) == 1, s_waitTimeout));

		await scenario.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(1, scenario.RaisedCount);

		fullGate.SetResult(new SemanticTokensResponse([0, 0, 5, 0, 0, 0, 6, 1, 1, 0]) { ResultId = "r1" });

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => scenario.RaisedCount == 2, s_waitTimeout));
		Assert.AreEqual(2, scenario.Host.Documents.GetSemanticTokens(document.DocumentUri).Tokens.Count);
	}
}

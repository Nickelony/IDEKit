using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the delta refresh of the whole document and the range request for the part a reader sees.</summary>
[TestClass]
public sealed class SemanticTokensDeltaAndRangeTests
{
	private const string Content = "local a = 1";

	private static readonly TimeSpan s_waitTimeout = TimeSpan.FromSeconds(5);

	private sealed class SemanticTokensTestHost : IDisposable
	{
		private readonly object _syncRoot = new();

		internal SemanticTokensTestHost(bool delta = true, bool range = true)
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

			SynchronizerHost = new SynchronizerTestHost(Client);
			Source = new SemanticTokensSource(context: SynchronizerHost.Context, requestRunner: SynchronizerHost.Runner, scheduler: SynchronizerHost.Scheduler, events: SynchronizerHost.Events);

			Source.SemanticTokensChanged += (_, eventArgs) =>
			{
				lock (_syncRoot)
					Raised.Add(eventArgs);
			};
		}

		internal FakeLanguageServerClient Client { get; }

		internal SynchronizerTestHost SynchronizerHost { get; }

		internal SemanticTokensSource Source { get; }

		internal List<SemanticTokensChangedEventArgs> Raised { get; } = [];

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

			SynchronizerHost.Synchronizer.Open(filePath, Content, hostVersion);
			Assert.IsTrue(await Client.WaitForMethodCountAsync("textDocument/didOpen", 1, s_waitTimeout));

			return SynchronizerHost.Documents.GetDocumentSnapshot(filePath) ?? throw new InvalidOperationException("The opened document should be tracked.");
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
			SynchronizerHost.Dispose();
			Client.Dispose();
		}
	}

	[TestMethod]
	public async Task Refresh_AfterAFullResultWithAnId_AsksForADeltaAndAppliesItsEdits()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		host.OnDelta = static _ => new SemanticTokensDeltaResponse(
			"r2",
			Data: null,
			[new SemanticTokensEditPayload(Start: 5, DeleteCount: 0, [0, 6, 1, 1, 0])]
		);

		await host.RefreshAsync(document);
		await host.RefreshAsync(document);

		var delta = (SemanticTokensDeltaParams)host.Requests.Single(static request => request is SemanticTokensDeltaParams);

		Assert.AreEqual("r1", delta.PreviousResultId);
		Assert.AreEqual(1, host.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreSequenceEqual(["keyword", "variable"], [.. host.Raised[1].Tokens.Select(static token => token.Type)]);
	}

	[TestMethod]
	public async Task Refresh_ThreadsTheResultIdOfEachDeltaIntoTheNextRequest()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		host.OnDelta = static _ => new SemanticTokensDeltaResponse("r-next", Data: null, Edits: []);

		await host.RefreshAsync(document);
		await host.RefreshAsync(document);
		await host.RefreshAsync(document);

		string[] previous = [.. host.Requests.OfType<SemanticTokensDeltaParams>().Select(static request => request.PreviousResultId)];

		Assert.AreSequenceEqual(["r1", "r-next"], previous);
	}

	[TestMethod]
	public async Task Refresh_WhenTheServerAnswersADeltaWithANewStream_ReplacesTheStream()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		host.OnDelta = static _ => new SemanticTokensDeltaResponse("r2", Data: [0, 6, 1, 1, 0], Edits: null);

		await host.RefreshAsync(document);
		await host.RefreshAsync(document);

		SemanticToken token = Assert.ContainsSingle(host.Raised[1].Tokens);

		Assert.AreEqual("variable", token.Type);
	}

	[TestMethod]
	public async Task Refresh_WhenTheEditsDoNotFitTheStoredStream_DropsItAndAsksForTheFullSetNext()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		host.OnDelta = static _ => new SemanticTokensDeltaResponse(
			"r2",
			Data: null,
			[new SemanticTokensEditPayload(Start: 500, DeleteCount: 1, Data: null)]
		);

		await host.RefreshAsync(document);

		Assert.AreEqual(1, host.Count(LspMethodNames.SemanticTokensFull));

		host.Source.Trigger(document);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => host.Count(LspMethodNames.SemanticTokensFullDelta) >= 1, s_waitTimeout));

		// The failed delta cleared the stored stream, so the next refresh falls back to a full request.
		await host.RefreshAsync(document);

		Assert.IsGreaterThanOrEqualTo(2, host.Count(LspMethodNames.SemanticTokensFull));
	}

	[TestMethod]
	public async Task Refresh_WhenTheLegendChangesUnderADelta_AsksForTheFullSetAgainInsteadOfMergingIntoTheOldStream()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.RefreshAsync(document);

		// The first delta is answered after the server changed its legend on the same connection, so the stored stream no longer decodes.
		int deltas = 0;

		host.OnDelta = _ =>
		{
			if (Interlocked.Increment(ref deltas) == 1)
				host.Client.SemanticTokenTypes = ["variable", "keyword"];

			return new SemanticTokensDeltaResponse("r2", Data: null, [new SemanticTokensEditPayload(Start: 5, DeleteCount: 0, [0, 6, 1, 1, 0])]);
		};

		await host.RefreshAsync(document);

		Assert.AreEqual(1, host.Count(LspMethodNames.SemanticTokensFullDelta), "The stream built under the old legend is not asked about again.");
		Assert.AreEqual(2, host.Count(LspMethodNames.SemanticTokensFull), "The retry asks for the full set under the new legend.");
	}

	[TestMethod]
	public async Task Refresh_OnAServerWithoutDeltas_AsksForTheFullSetEveryTime()
	{
		using var host = new SemanticTokensTestHost(delta: false);
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.RefreshAsync(document);
		await host.RefreshAsync(document);

		Assert.AreEqual(2, host.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreEqual(0, host.Count(LspMethodNames.SemanticTokensFullDelta));
	}

	[TestMethod]
	public async Task Refresh_WhenTheFullResultCarriesNoId_AsksForTheFullSetNext()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		host.OnFull = static _ => new SemanticTokensResponse([0, 0, 5, 0, 0]);

		await host.RefreshAsync(document);
		await host.RefreshAsync(document);

		Assert.AreEqual(2, host.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreEqual(0, host.Count(LspMethodNames.SemanticTokensFullDelta));
	}

	[TestMethod]
	public async Task Refresh_WhenTheDeltaAnswerCannotBeRead_DropsTheStreamAndAsksForTheFullSetNext()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		host.OnDelta = static _ => throw new JsonException("A stream entry that is no integer.");

		await host.RefreshAsync(document);

		host.Source.Trigger(document);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => host.Count(LspMethodNames.SemanticTokensFullDelta) >= 1, s_waitTimeout));

		await host.RefreshAsync(document);

		Assert.IsGreaterThanOrEqualTo(2, host.Count(LspMethodNames.SemanticTokensFull));
	}

	[TestMethod]
	public async Task Refresh_WhenADeltaAnswerCarriesNoId_AsksForTheFullSetNext()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		host.OnDelta = static _ => new SemanticTokensDeltaResponse(ResultId: null, Data: null, Edits: []);

		await host.RefreshAsync(document);
		await host.RefreshAsync(document);
		await host.RefreshAsync(document);

		Assert.AreEqual(2, host.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreEqual(1, host.Count(LspMethodNames.SemanticTokensFullDelta));
	}

	[TestMethod]
	public async Task Refresh_AfterTheConnectionGenerationChanged_AsksForTheFullSetAgain()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.RefreshAsync(document);
		host.Client.ConnectionGeneration = 2;
		await host.RefreshAsync(document);

		Assert.AreEqual(2, host.Count(LspMethodNames.SemanticTokensFull));
		Assert.AreEqual(0, host.Count(LspMethodNames.SemanticTokensFullDelta));
	}

	[TestMethod]
	public async Task Cancel_DropsTheStoredStream()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.RefreshAsync(document);
		host.Source.Cancel(document.DocumentUri);
		await host.RefreshAsync(document);

		Assert.AreEqual(2, host.Count(LspMethodNames.SemanticTokensFull));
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
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua", hostVersion: 5);

		await host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 6,
			endOffset: 7,
			cancellationToken: CancellationToken.None
		);

		var request = (SemanticTokensRangeParams)Assert.ContainsSingle(host.Requests.OfType<SemanticTokensRangeParams>());

		Assert.AreEqual(new PositionPayload(0, 6), request.Range.Start);
		Assert.AreEqual(new PositionPayload(0, 7), request.Range.End);
		Assert.AreEqual(1, host.RaisedCount);
		Assert.AreEqual("keyword", Assert.ContainsSingle(host.SynchronizerHost.Documents.GetSemanticTokens(document.DocumentUri).Tokens).Type);
		Assert.AreEqual(5L, host.Raised[0].Version);
	}

	[TestMethod]
	public async Task RequestRangeAsync_WhenTheDocumentMovedOnBeforeTheAnswer_StoresTheSetAndStatesTheVersionOfTheTextItDescribes()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua", hostVersion: 10);
		var rangeGate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.Client.SendRequestHandler = (method, parameters, token) =>
		{
			lock (host.Requests)
				host.Requests.Add(parameters);

			return method switch
			{
				LspMethodNames.SemanticTokensRange => rangeGate.Task.WaitAsync(token),
				_ => Task.FromResult<object?>(null),
			};
		};

		Task request = host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => host.Count(LspMethodNames.SemanticTokensRange) == 1, s_waitTimeout));

		// The person typed, and the host published the new text before the server answered for the lines on show.
		host.SynchronizerHost.Synchronizer.Update(TestPaths.Script("a.lua"), "local a = 12", hostVersion: 11);
		Assert.IsTrue(await host.Client.WaitForMethodCountAsync("textDocument/didChange", 1, s_waitTimeout));

		rangeGate.SetResult(new SemanticTokensResponse([0, 0, 5, 0, 0]));
		await request;

		Assert.AreEqual(1, host.RaisedCount);
		Assert.AreEqual(10L, host.Raised[0].Version);
		Assert.AreEqual("keyword", Assert.ContainsSingle(host.SynchronizerHost.Documents.GetSemanticTokens(document.DocumentUri).Tokens).Type);
	}

	[TestMethod]
	public async Task RequestRangeAsync_ClampsOffsetsOutsideTheDocument()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: -5,
			endOffset: 500,
			cancellationToken: CancellationToken.None
		);

		SemanticTokensRangeParams request = host.Requests.OfType<SemanticTokensRangeParams>().Single();

		Assert.AreEqual(new PositionPayload(0, 0), request.Range.Start);
		Assert.AreEqual(new PositionPayload(0, Content.Length), request.Range.End);
	}

	[TestMethod]
	public async Task RequestRangeAsync_AfterTheFullResultOfTheSameVersion_SendsNothing()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.RefreshAsync(document);
		int raised = host.RaisedCount;

		await host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(raised, host.RaisedCount);
		Assert.AreEqual(0, host.Count(LspMethodNames.SemanticTokensRange));
	}

	[TestMethod]
	public async Task RequestRangeAsync_AfterTheFullResultOfAnEarlierText_SendsTheRange()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua", hostVersion: 5);

		await host.RefreshAsync(document);

		host.SynchronizerHost.Synchronizer.Update(TestPaths.Script("a.lua"), "local a = 12", hostVersion: 6);
		Assert.IsTrue(await host.Client.WaitForMethodCountAsync("textDocument/didChange", 1, s_waitTimeout));

		await host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(1, host.Count(LspMethodNames.SemanticTokensRange));
	}

	[TestMethod]
	public async Task RequestRangeAsync_BeforeTheFullResult_IsReplacedByIt()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		await host.RefreshAsync(document);

		Assert.AreEqual(2, host.RaisedCount);
		Assert.AreEqual(1, host.SynchronizerHost.Documents.GetSemanticTokens(document.DocumentUri).Tokens.Count);
	}

	[TestMethod]
	public async Task RequestRangeAsync_OnAServerWithoutRangeSupport_SendsNothing()
	{
		using var host = new SemanticTokensTestHost(range: false);
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");

		await host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(0, host.Count(LspMethodNames.SemanticTokensRange));
		Assert.AreEqual(0, host.RaisedCount);
	}

	[TestMethod]
	public async Task RequestRangeAsync_ForADocumentTheProviderDoesNotTrack_SendsNothing()
	{
		using var host = new SemanticTokensTestHost();

		await host.Source.RequestRangeAsync(
			documentUri: TestDocumentUris.Of(TestPaths.Script("untracked.lua")),
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(0, host.Count(LspMethodNames.SemanticTokensRange));
	}

	[TestMethod]
	public async Task RequestRangeAsync_DoesNotCancelTheRefreshOfTheWholeDocument()
	{
		using var host = new SemanticTokensTestHost();
		MirroredDocumentSnapshot document = await host.OpenAsync("a.lua");
		var fullGate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.Client.SendRequestHandler = (method, parameters, token) =>
		{
			host.Requests.Add(parameters);

			return method switch
			{
				LspMethodNames.SemanticTokensFull => fullGate.Task.WaitAsync(token),
				_ => Task.FromResult<object?>(new SemanticTokensResponse([0, 0, 5, 0, 0])),
			};
		};

		host.Source.Trigger(document);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => host.Count(LspMethodNames.SemanticTokensFull) == 1, s_waitTimeout));

		await host.Source.RequestRangeAsync(
			documentUri: document.DocumentUri,
			startOffset: 0,
			endOffset: 5,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(1, host.RaisedCount);

		fullGate.SetResult(new SemanticTokensResponse([0, 0, 5, 0, 0, 0, 6, 1, 1, 0]) { ResultId = "r1" });

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => host.RaisedCount == 2, s_waitTimeout));
		Assert.AreEqual(2, host.SynchronizerHost.Documents.GetSemanticTokens(document.DocumentUri).Tokens.Count);
	}
}

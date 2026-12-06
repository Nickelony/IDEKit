using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class WorkspaceSymbolMergerTests
{
	private static WorkspaceSymbol Symbol(string name, DocumentSymbolKind kind, string path, string? container = null, int? line = null)
	{
		return new(
			name,
			kind,

			new WorkspaceSymbolLocation(
				TestDocumentUris.Of(path),
				line is { } at ? new TextPositionRange(new TextPosition(at, 2), new TextPosition(at, 2 + name.Length)) : null
			)
		)
		{
			ContainerName = container,
		};
	}

	private static string[] Names(WorkspaceSymbolMergeResult merged) => [.. merged.Entries.Select(entry => entry.Symbol.Name)];

	private Task<WorkspaceSymbolMergeResult> MergeAsync(WorkspaceSymbolMerger merger, string query = "u") =>
		merger.MergeAsync(new WorkspaceSymbolRequest(query), TestContext.CancellationToken);

	[TestMethod]
	public async Task MergeAsync_ListsTheSymbolsOfSeveralProvidersInProviderOrder()
	{
		var lua = new RecordingWorkspaceSymbolProvider(
			Symbol("fromLua", DocumentSymbolKind.Function, "a.lua"),
			Symbol("alsoLua", DocumentSymbolKind.Variable, "a.lua")
		);

		var csharp = new RecordingWorkspaceSymbolProvider(Symbol("FromCSharp", DocumentSymbolKind.Class, "A.cs"));

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([csharp, lua], new DocumentIdentityPolicy()), "from");

		Assert.AreSequenceEqual(["FromCSharp", "fromLua", "alsoLua"], Names(merged));
		Assert.AreSame(csharp, merged.Entries[0].Provider);
		Assert.AreSame(lua, merged.Entries[1].Provider);
		Assert.AreSame(lua, merged.Entries[2].Provider);
		Assert.IsEmpty(merged.Faults);
	}

	[TestMethod]
	public async Task MergeAsync_SendsTheSameRequestToEveryProvider()
	{
		var first = new RecordingWorkspaceSymbolProvider();
		var second = new RecordingWorkspaceSymbolProvider();

		await MergeAsync(new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()), "util");

		Assert.AreSequenceEqual(["util"], [.. first.Queries]);
		Assert.AreSequenceEqual(["util"], [.. second.Queries]);
	}

	[TestMethod]
	public async Task MergeAsync_WithNoProviders_ListsNothing()
	{
		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([], new DocumentIdentityPolicy()));

		Assert.IsEmpty(merged.Entries);
		Assert.IsEmpty(merged.Faults);
	}

	[TestMethod]
	public async Task MergeAsync_ListsASymbolThatTwoProvidersListAlikeOnceUnderTheFirstProvider()
	{
		var first = new RecordingWorkspaceSymbolProvider(Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", container: "Core"));
		var second = new RecordingWorkspaceSymbolProvider(Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", container: "Core"));

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()));

		Assert.HasCount(1, merged.Entries);
		Assert.AreSame(first, merged.Entries[0].Provider);
	}

	[TestMethod]
	public async Task MergeAsync_ASymbolThatOneProviderListsTwice_StaysTwoUnderUniqueKeys()
	{
		var server = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "helperRun", kind: DocumentSymbolKind.Variable, path: "main.lua", line: 4),
			Symbol(name: "helperRun", kind: DocumentSymbolKind.Variable, path: "main.lua", line: 4)
		);

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([server], new DocumentIdentityPolicy()), "helper");

		Assert.AreSequenceEqual(["Variable||helperRun|4:2", "Variable||helperRun|4:2|#2"], [.. merged.Entries.Select(entry => entry.Key)]);
	}

	[TestMethod]
	public async Task MergeAsync_TheDuplicateRuleHoldsAcrossProvidersOnly_SoALaterProviderLeavesOutWhatAnEarlierOneListed()
	{
		var first = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua"),
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua")
		);

		var second = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua"),
			Symbol(name: "Other", kind: DocumentSymbolKind.Class, path: "util.lua")
		);

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()));

		Assert.AreSequenceEqual(["Util", "Util", "Other"], Names(merged));
		Assert.AreSame(first, merged.Entries[0].Provider);
		Assert.AreSame(first, merged.Entries[1].Provider);
		Assert.AreSame(second, merged.Entries[2].Provider);
	}

	[TestMethod]
	public async Task MergeAsync_SymbolsThatDifferInTheStartTheKindTheContainerOrTheDocument_AreNotDuplicates()
	{
		var server = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", line: 3),
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", line: 9),
			Symbol(name: "Util", kind: DocumentSymbolKind.Function, path: "util.lua", line: 3),
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", container: "Core", line: 3),
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "other.lua", line: 3)
		);

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([server], new DocumentIdentityPolicy()));

		Assert.HasCount(5, merged.Entries);

		Assert.HasCount(
			4,

			merged
				.Entries.Where(entry => entry.Symbol.Location.DocumentUri.ToString() == TestDocumentUris.Of("util.lua").ToString())
				.Select(entry => entry.Key)
				.Distinct()
		);
	}

	[TestMethod]
	public async Task MergeAsync_TwoSymbolsWithoutARange_BothStayAndTakeUniqueKeys()
	{
		var server = new RecordingWorkspaceSymbolProvider(
			Symbol("Util", DocumentSymbolKind.Class, "util.lua"),
			Symbol("Util", DocumentSymbolKind.Class, "util.lua"),
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", line: 0)
		);

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([server], new DocumentIdentityPolicy()));

		// The keys of the symbols that a provider lists alike are told apart by an occurrence suffix, so a row keyed by a key has one symbol.
		Assert.AreSequenceEqual(["Class||Util|?", "Class||Util|?|#2", "Class||Util|0:2"], [.. merged.Entries.Select(entry => entry.Key)]);
	}

	[TestMethod]
	public async Task MergeAsync_TheKeysOfOneDocumentAreUniqueInTheMergedList_AndTheOccurrenceOfAKeyIsNumberedPerProvider()
	{
		var first = new RecordingWorkspaceSymbolProvider(
			Symbol("Util", DocumentSymbolKind.Class, "util.lua"),
			Symbol("Util", DocumentSymbolKind.Class, "util.lua"),
			Symbol("Util", DocumentSymbolKind.Class, "util.lua")
		);

		var second = new RecordingWorkspaceSymbolProvider(
			Symbol("Util", DocumentSymbolKind.Class, "other.lua"),
			Symbol("Util", DocumentSymbolKind.Class, "other.lua")
		);

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()));

		Assert.HasCount(5, merged.Entries);

		foreach (IGrouping<string, WorkspaceSymbolEntry> document in merged.Entries.GroupBy(entry => entry.Symbol.Location.DocumentUri.ToString()))
			Assert.HasCount(document.Count(), document.Select(entry => entry.Key).Distinct());

		Assert.AreSequenceEqual(
			["Class||Util|?", "Class||Util|?|#2", "Class||Util|?|#3"],
			[.. merged.Entries.Where(entry => entry.Provider == first).Select(entry => entry.Key)]
		);

		Assert.AreSequenceEqual(
			["Class||Util|?", "Class||Util|?|#2"],
			[.. merged.Entries.Where(entry => entry.Provider == second).Select(entry => entry.Key)]
		);
	}

	[TestMethod]
	public async Task MergeAsync_AKeyStaysTheSameFromRequestToRequest()
	{
		var server = new RecordingWorkspaceSymbolProvider(Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", line: 3));
		var merger = new WorkspaceSymbolMerger([server], new DocumentIdentityPolicy());

		WorkspaceSymbolEntry first = (await MergeAsync(merger, "u")).Entries.Single();
		WorkspaceSymbolEntry second = (await MergeAsync(merger, "ut")).Entries.Single();

		Assert.AreEqual("Class||Util|3:2", first.Key);
		Assert.AreEqual(first.Key, second.Key);
	}

	[TestMethod]
	public async Task MergeAsync_TheComparerOfTheConstructorDecidesWhichDocumentUrisAreTheSameDocument()
	{
		string folder = Path.Combine(Path.GetTempPath(), "WS");

		var upper = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: Path.Combine(folder, "Util.lua"), line: 3)
		);

		var lower = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: Path.Combine(folder, "util.lua"), line: 3)
		);

		var caseSensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive };
		var caseInsensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };

		WorkspaceSymbolMergeResult ordinal = await MergeAsync(new WorkspaceSymbolMerger([upper, lower], caseSensitive));
		WorkspaceSymbolMergeResult ignoringCase = await MergeAsync(new WorkspaceSymbolMerger([upper, lower], caseInsensitive));

		Assert.HasCount(2, ordinal.Entries);
		Assert.HasCount(1, ignoringCase.Entries);
		Assert.AreSame(upper, ignoringCase.Entries[0].Provider);
	}

	[TestMethod]
	public async Task MergeAsync_AProviderThatThrows_CostsOnlyItsOwnSymbols()
	{
		var broken = new RecordingWorkspaceSymbolProvider { Failure = new InvalidOperationException("The server fell over.") };
		var healthy = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([broken, healthy], new DocumentIdentityPolicy()));

		Assert.AreSequenceEqual(["Util"], Names(merged));
		Assert.HasCount(1, merged.Faults);
		Assert.AreEqual("The server fell over.", merged.Faults[0].Message);
	}

	[TestMethod]
	public async Task MergeAsync_APrivateCancellationOfAProvider_IsAFailureOfThatProviderOnly()
	{
		var timedOut = new RecordingWorkspaceSymbolProvider { Failure = new OperationCanceledException("The request timed out.") };
		var healthy = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([timedOut, healthy], new DocumentIdentityPolicy()));

		Assert.HasCount(1, merged.Entries);
		Assert.HasCount(1, merged.Faults);
	}

	[TestMethod]
	public async Task MergeAsync_ListsTheFailuresInProviderOrderWhateverTheOrderOfTheAnswers()
	{
		// The first provider answers last, so a list in the order of the answers would put the second failure first.
		var slowest = new RecordingWorkspaceSymbolProvider
		{
			Delay = TimeSpan.FromMilliseconds(120),
			Failure = new InvalidOperationException("first"),
		};

		var fastest = new RecordingWorkspaceSymbolProvider
		{
			Delay = TimeSpan.FromMilliseconds(5),
			Failure = new InvalidOperationException("second"),
		};

		var healthy = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"))
		{
			Delay = TimeSpan.FromMilliseconds(30),
		};

		WorkspaceSymbolMergeResult merged = await MergeAsync(new WorkspaceSymbolMerger([slowest, fastest, healthy], new DocumentIdentityPolicy()));

		Assert.AreSequenceEqual(["first", "second"], [.. merged.Faults.Select(fault => fault.Message)]);
		Assert.AreSequenceEqual(["Util"], Names(merged));
	}

	[TestMethod]
	public async Task MergeAsync_AProviderThatAnswersNull_ListsNothing()
	{
		var healthy = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));

		WorkspaceSymbolMergeResult merged = await MergeAsync(
			new WorkspaceSymbolMerger([new NullAnsweringProvider(), healthy], new DocumentIdentityPolicy())
		);

		Assert.AreSequenceEqual(["Util"], Names(merged));
		Assert.IsEmpty(merged.Faults);
	}

	[TestMethod]
	public async Task MergeAsync_CancelsTheRequestOfEveryProviderWithTheToken()
	{
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var first = new RecordingWorkspaceSymbolProvider { Gate = gate };
		var second = new RecordingWorkspaceSymbolProvider { Gate = gate };
		var merger = new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy());

		using var source = new CancellationTokenSource();

		Task<WorkspaceSymbolMergeResult> merging = merger.MergeAsync(new WorkspaceSymbolRequest("u"), source.Token);

		Assert.IsFalse(first.Tokens[0].IsCancellationRequested);

		await source.CancelAsync();

		Assert.IsTrue(first.Tokens[0].IsCancellationRequested);
		Assert.IsTrue(second.Tokens[0].IsCancellationRequested);
		await Assert.ThrowsAsync<OperationCanceledException>(() => merging);
	}

	[TestMethod]
	public async Task MergeAsync_ProviderThatAnswersNothingOnceTheQueryIsCanceled_ReportsTheCancellation()
	{
		using var source = new CancellationTokenSource();
		var merger = new WorkspaceSymbolMerger([new CancelingProvider(source)], new DocumentIdentityPolicy());

		// The provider returns an empty list instead of throwing, so only the merger can tell the query was canceled.
		await Assert.ThrowsAsync<OperationCanceledException>(() => merger.MergeAsync(new WorkspaceSymbolRequest("u"), source.Token));
	}

	[TestMethod]
	public async Task MergeAsync_AsksEveryProviderBeforeTheFirstOneAnswers()
	{
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var first = new RecordingWorkspaceSymbolProvider { Gate = gate };
		var second = new RecordingWorkspaceSymbolProvider { Gate = gate };

		Task<WorkspaceSymbolMergeResult> merging = MergeAsync(new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()));

		Assert.HasCount(1, first.Queries);
		Assert.HasCount(1, second.Queries);
		Assert.IsFalse(merging.IsCompleted);

		gate.SetResult(true);
		await merging;
	}

	[TestMethod]
	public async Task MergeAsync_KeepsTheProvidersThatTheMergerWasCreatedWith()
	{
		var first = new RecordingWorkspaceSymbolProvider(Symbol("One", DocumentSymbolKind.Class, "a.lua"));
		var second = new RecordingWorkspaceSymbolProvider(Symbol("Two", DocumentSymbolKind.Class, "b.lua"));

		List<IWorkspaceSymbolProvider> providers = [first];
		var merger = new WorkspaceSymbolMerger(providers, new DocumentIdentityPolicy());

		providers.Add(second);

		Assert.AreSequenceEqual(["One"], Names(await MergeAsync(merger, "o")));
	}

	[TestMethod]
	public async Task MergeStreamingAsync_ReportsTheEntriesSoFarWithoutDuplicatesAndMergesWhatTheProvidersReturn()
	{
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		WorkspaceSymbol util = Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", line: 3);
		WorkspaceSymbol other = Symbol("Other", DocumentSymbolKind.Class, "other.lua");

		var first = new RecordingWorkspaceSymbolProvider(Symbol("Last", DocumentSymbolKind.Class, "last.lua")) { Gate = gate };
		var second = new RecordingWorkspaceSymbolProvider { Gate = gate };
		var reports = new List<string[]>();

		Task<WorkspaceSymbolMergeResult> merging = new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()).MergeStreamingAsync(
			new WorkspaceSymbolRequest("u"),
			new SynchronousProgress(entries => reports.Add([.. entries.Select(entry => entry.Symbol.Name)])),
			TestContext.CancellationToken
		);

		first.Progress!.Report([util]);
		second.Progress!.Report([util, other]);
		second.Progress!.Report([util]);

		Assert.HasCount(2, reports);
		Assert.AreSequenceEqual(["Util"], reports[0]);
		Assert.AreSequenceEqual(["Util", "Other"], reports[1]);
		Assert.IsFalse(merging.IsCompleted);

		gate.SetResult(true);

		Assert.AreSequenceEqual(["Last"], Names(await merging));
	}

	[TestMethod]
	public async Task MergeStreamingAsync_TheSymbolsOfOneProviderAllStay_AndALaterProviderLeavesOutWhatAnEarlierOneListed()
	{
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var first = new RecordingWorkspaceSymbolProvider { Gate = gate };
		var second = new RecordingWorkspaceSymbolProvider { Gate = gate };

		IReadOnlyList<WorkspaceSymbolEntry>? latest = null;

		Task<WorkspaceSymbolMergeResult> merging = new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()).MergeStreamingAsync(
			new WorkspaceSymbolRequest("u"),
			new SynchronousProgress(entries => latest = entries),
			TestContext.CancellationToken
		);

		first.Progress!.Report([Symbol("Util", DocumentSymbolKind.Class, "util.lua"), Symbol("Util", DocumentSymbolKind.Class, "util.lua")]);
		second.Progress!.Report([Symbol("Util", DocumentSymbolKind.Class, "util.lua"), Symbol("Other", DocumentSymbolKind.Class, "util.lua")]);

		Assert.AreSequenceEqual(["Class||Util|?", "Class||Util|?|#2", "Class||Other|?"], [.. latest!.Select(entry => entry.Key)]);

		gate.SetResult(true);
		await merging;
	}

	[TestMethod]
	public async Task MergeStreamingAsync_ReportsTheProviderThatListedTheEntry()
	{
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var first = new RecordingWorkspaceSymbolProvider { Gate = gate };
		var second = new RecordingWorkspaceSymbolProvider { Gate = gate };

		IReadOnlyList<WorkspaceSymbolEntry>? latest = null;

		Task<WorkspaceSymbolMergeResult> merging = new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy()).MergeStreamingAsync(
			new WorkspaceSymbolRequest("u"),
			new SynchronousProgress(entries => latest = entries),
			TestContext.CancellationToken
		);

		second.Progress!.Report([Symbol("Util", DocumentSymbolKind.Class, "util.lua")]);

		Assert.AreSame(second, latest!.Single().Provider);

		gate.SetResult(true);
		await merging;
	}

	[TestMethod]
	public async Task MergeStreamingAsync_AsksAProviderThatDoesNotStreamForTheWholeList()
	{
		var plain = new PlainProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));
		var streaming = new RecordingWorkspaceSymbolProvider(Symbol("Other", DocumentSymbolKind.Class, "other.lua"));
		var reports = new List<string[]>();

		WorkspaceSymbolMergeResult merged = await new WorkspaceSymbolMerger([plain, streaming], new DocumentIdentityPolicy()).MergeStreamingAsync(
			new WorkspaceSymbolRequest("u"),
			new SynchronousProgress(entries => reports.Add([.. entries.Select(entry => entry.Symbol.Name)])),
			TestContext.CancellationToken
		);

		Assert.AreEqual(1, plain.Calls);
		Assert.AreEqual(1, streaming.StreamingQueryCount);
		Assert.IsEmpty(reports);
		Assert.AreSequenceEqual(["Util", "Other"], Names(merged));
	}

	[TestMethod]
	public async Task MergeAsync_AsksEveryProviderForTheWholeListWithoutTheStreamingMethod()
	{
		var provider = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));

		await MergeAsync(new WorkspaceSymbolMerger([provider], new DocumentIdentityPolicy()));

		Assert.AreEqual(0, provider.StreamingQueryCount);
	}

	[TestMethod]
	public async Task MergeStreamingAsync_AProviderThatThrows_CostsOnlyItsOwnSymbols()
	{
		var broken = new RecordingWorkspaceSymbolProvider { Failure = new InvalidOperationException("The server fell over.") };
		var healthy = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));

		WorkspaceSymbolMergeResult merged = await new WorkspaceSymbolMerger([broken, healthy], new DocumentIdentityPolicy()).MergeStreamingAsync(
			new WorkspaceSymbolRequest("u"),
			new SynchronousProgress(_ => { }),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["Util"], Names(merged));
		Assert.HasCount(1, merged.Faults);
	}

	[TestMethod]
	public async Task MergeStreamingAsync_RejectsNullArguments()
	{
		var merger = new WorkspaceSymbolMerger([], new DocumentIdentityPolicy());

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			merger.MergeStreamingAsync(null!, new SynchronousProgress(_ => { }), TestContext.CancellationToken)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			merger.MergeStreamingAsync(new WorkspaceSymbolRequest("u"), null!, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_AnswersTheMergedSymbolsInProviderOrder()
	{
		var first = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", line: 3),
			Symbol("Other", DocumentSymbolKind.Class, "other.lua")
		);

		var second = new RecordingWorkspaceSymbolProvider(
			Symbol(name: "Util", kind: DocumentSymbolKind.Class, path: "util.lua", line: 3),
			Symbol("Extra", DocumentSymbolKind.Class, "extra.lua")
		);

		IWorkspaceSymbolProvider merger = new WorkspaceSymbolMerger([first, second], new DocumentIdentityPolicy());

		IReadOnlyList<WorkspaceSymbol> symbols = await merger.GetWorkspaceSymbolsAsync(
			new WorkspaceSymbolRequest("u"),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["Util", "Other", "Extra"], [.. symbols.Select(symbol => symbol.Name)]);
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_ReportsEachFailureInProviderOrderAfterAllProvidersAnswered()
	{
		var slowest = new RecordingWorkspaceSymbolProvider
		{
			Delay = TimeSpan.FromMilliseconds(80),
			Failure = new InvalidOperationException("first"),
		};

		var fastest = new RecordingWorkspaceSymbolProvider { Failure = new InvalidOperationException("second") };
		var healthy = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));

		List<string> faults = [];

		var merger = new WorkspaceSymbolMerger(
			[slowest, fastest, healthy],
			new DocumentIdentityPolicy(),
			reportFault: fault => faults.Add(fault.Message)
		);

		IReadOnlyList<WorkspaceSymbol> symbols = await merger.GetWorkspaceSymbolsAsync(
			new WorkspaceSymbolRequest("u"),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["first", "second"], faults);
		Assert.AreSequenceEqual(["Util"], [.. symbols.Select(symbol => symbol.Name)]);
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_WithoutACallback_DropsTheFailures()
	{
		var broken = new RecordingWorkspaceSymbolProvider { Failure = new InvalidOperationException("The server fell over.") };
		var healthy = new RecordingWorkspaceSymbolProvider(Symbol("Util", DocumentSymbolKind.Class, "util.lua"));
		var merger = new WorkspaceSymbolMerger([broken, healthy], new DocumentIdentityPolicy());

		IReadOnlyList<WorkspaceSymbol> symbols = await merger.GetWorkspaceSymbolsAsync(
			new WorkspaceSymbolRequest("u"),
			TestContext.CancellationToken
		);

		Assert.HasCount(1, symbols);
	}

	[TestMethod]
	public async Task MergeAsync_NeverCallsTheCallbackOfTheConstructor()
	{
		var broken = new RecordingWorkspaceSymbolProvider { Failure = new InvalidOperationException("The server fell over.") };
		List<Exception> faults = [];

		WorkspaceSymbolMergeResult merged = await MergeAsync(
			new WorkspaceSymbolMerger([broken], new DocumentIdentityPolicy(), reportFault: faults.Add)
		);

		Assert.HasCount(1, merged.Faults);
		Assert.IsEmpty(faults);
	}

	[TestMethod]
	public async Task Members_RejectNullArguments()
	{
		var merger = new WorkspaceSymbolMerger([], new DocumentIdentityPolicy());

		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceSymbolMerger(null!, new DocumentIdentityPolicy()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceSymbolMerger([], null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceSymbolMerger([null!], new DocumentIdentityPolicy()));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => merger.MergeAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => merger.GetWorkspaceSymbolsAsync(null!, TestContext.CancellationToken));
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed class SynchronousProgress(Action<IReadOnlyList<WorkspaceSymbolEntry>> record) : IProgress<IReadOnlyList<WorkspaceSymbolEntry>>
	{
		public void Report(IReadOnlyList<WorkspaceSymbolEntry> value) => record(value);
	}

	private sealed class PlainProvider(params WorkspaceSymbol[] symbols) : IWorkspaceSymbolProvider
	{
		public int Calls { get; private set; }

		public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
			WorkspaceSymbolRequest request,
			CancellationToken cancellationToken = default
		)
		{
			Calls++;
			return Task.FromResult<IReadOnlyList<WorkspaceSymbol>>(symbols);
		}
	}

	private sealed class CancelingProvider(CancellationTokenSource source) : IWorkspaceSymbolProvider
	{
		public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
			WorkspaceSymbolRequest request,
			CancellationToken cancellationToken = default
		)
		{
			source.Cancel();
			return Task.FromResult<IReadOnlyList<WorkspaceSymbol>>([]);
		}
	}

	private sealed class NullAnsweringProvider : IWorkspaceSymbolProvider
	{
		public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
			WorkspaceSymbolRequest request,
			CancellationToken cancellationToken = default
		)
		{
			return Task.FromResult<IReadOnlyList<WorkspaceSymbol>>(null!);
		}
	}
}

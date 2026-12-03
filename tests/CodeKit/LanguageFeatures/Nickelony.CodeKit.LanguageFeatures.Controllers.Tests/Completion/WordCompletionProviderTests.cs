using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies the words that the word completion offers.</summary>
[TestClass]
public sealed partial class WordCompletionProviderTests
{
	private static async Task<string[]> LabelsAsync(string text, int caretOffset = -1, WordCompletionOptions? options = null)
	{
		var provider = new WordCompletionProvider(options);

		IReadOnlyList<CompletionItem> items = await provider.GetCompletionItemsAsync(
			new CompletionRequest(TestDocumentUris.NonFile, text, caretOffset < 0 ? text.Length : caretOffset)
		);

		return [.. items.Select(item => item.Label)];
	}

	[TestMethod]
	public async Task TheWordsOfTheDocument_AreOfferedOnce()
	{
		string[] labels = await LabelsAsync("alpha beta alpha gamma\n", caretOffset: 0);
		Assert.AreSequenceEqual(["alpha", "beta", "gamma"], labels, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task TheWordsNearestToTheCaret_ComeFirst()
	{
		const string text = "far_word\n\n\nnear_word  caret_here";

		string[] labels = await LabelsAsync(text, caretOffset: text.IndexOf("caret_here", StringComparison.Ordinal));

		Assert.AreEqual("near_word", labels[0]);
		Assert.AreEqual("far_word", labels[^1]);
	}

	[TestMethod]
	public async Task TheWordBeingTyped_IsNotOfferedUnlessTheTextHoldsItElsewhere()
	{
		const string text = "fooba\nother foobar";

		string[] atTheTypedWord = await LabelsAsync(text, caretOffset: 5);

		Assert.AreSequenceEqual(["other", "foobar"], atTheTypedWord, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);

		string[] withTheWordElsewhere = await LabelsAsync("foo\nfoo", caretOffset: 3);

		Assert.AreSequenceEqual(["foo"], withTheWordElsewhere, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task TheShortWords_StayOut()
	{
		string[] labels = await LabelsAsync("if x then call\n");

		Assert.AreSequenceEqual(["then", "call"], labels, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);

		Assert.AreSequenceEqual(
			["if", "x", "then", "call"],
			await LabelsAsync("if x then call\n", options: new WordCompletionOptions { MinWordCharacters = 1 }),
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public async Task TheListStopsAtTheMaximumNumberOfItems()
	{
		string text = string.Join(' ', Enumerable.Range(0, 50).Select(index => $"word{index:D2}"));

		// The caret is in the first word, which is being typed, so the nearest words are the ones after it.
		string[] labels = await LabelsAsync(text, caretOffset: 0, options: new WordCompletionOptions { MaxItems = 5 });

		Assert.AreSequenceEqual(["word01", "word02", "word03", "word04", "word05"], labels);
	}

	[TestMethod]
	public async Task TheWordsOfTheOtherDocuments_FollowTheWordsOfTheDocument()
	{
		var options = new WordCompletionOptions { GetOtherDocumentTexts = () => ["shared_name other_name\n", "last_name\n"] };

		string[] labels = await LabelsAsync("own_name shared_name\n", options: options);

		// The words of the document come nearest first, then the words of the other documents in alphabetical order.
		Assert.AreSequenceEqual(["shared_name", "own_name", "last_name", "other_name"], labels);
	}

	[TestMethod]
	public async Task AWordOfAnotherDocument_SaysSoInItsDetail()
	{
		var provider = new WordCompletionProvider(new WordCompletionOptions { GetOtherDocumentTexts = () => ["elsewhere\n"] });
		IReadOnlyList<CompletionItem> items = await provider.GetCompletionItemsAsync(new CompletionRequest(TestDocumentUris.NonFile, "inside\n", 7));

		Assert.AreEqual("in this document", items.Single(item => item.Label == "inside").Detail);
		Assert.AreEqual("in an open document", items.Single(item => item.Label == "elsewhere").Detail);
		Assert.IsTrue(items.All(item => item.Kind == CompletionItemKind.Text));
	}

	[TestMethod]
	public async Task TheSortTextOfTheItems_FollowsTheirOrder()
	{
		var provider = new WordCompletionProvider();

		IReadOnlyList<CompletionItem> items = await provider.GetCompletionItemsAsync(
			new CompletionRequest(TestDocumentUris.NonFile, "zeta alpha beta\n", 0)
		);

		Assert.AreSequenceEqual(
			[.. items.Select(item => item.Label)],
			[.. items.OrderBy(item => item.SortText, StringComparer.Ordinal).Select(item => item.Label)]
		);
	}

	[TestMethod]
	public async Task AWordPattern_DecidesWhatAWordIs()
	{
		var options = new WordCompletionOptions { WordPattern = HyphenatedWord() };

		string[] labels = await LabelsAsync("my-long-name and x1\n", options: options);

		Assert.AreSequenceEqual(["my-long-name", "and"], labels, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task APatternThatRunsPastItsTimeout_OffersTheWordsFoundBefore()
	{
		var options = new WordCompletionOptions { WordPattern = new Regex(@"(a+)+$", RegexOptions.None, TimeSpan.FromMilliseconds(20)) };

		string[] labels = await LabelsAsync(new string('a', 60) + "!", options: options);

		Assert.IsEmpty(labels);
	}

	[TestMethod]
	public async Task ARequestOverASnapshot_Works()
	{
		var provider = new WordCompletionProvider();
		var request = new CompletionRequest(TestDocumentUris.NonFile, new StringTextSnapshot("snapshot_word\n"), 14);

		Assert.AreEqual("snapshot_word", (await provider.GetCompletionItemsAsync(request)).Single().Label);
	}

	[TestMethod]
	public async Task ACanceledToken_Cancels()
	{
		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		string text = string.Join(' ', Enumerable.Range(0, 5000).Select(index => $"word{index}"));
		var provider = new WordCompletionProvider();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
			provider.GetCompletionItemsAsync(new CompletionRequest(TestDocumentUris.NonFile, text, 0), source.Token)
		);
	}

	[TestMethod]
	public void TheOptions_CheckTheirBounds()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new WordCompletionOptions { MinWordCharacters = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new WordCompletionOptions { MaxItems = 0 });
		Assert.AreEqual(3, WordCompletionOptions.Default.MinWordCharacters);
		Assert.AreEqual(2000, WordCompletionOptions.Default.MaxItems);
	}

	[TestMethod]
	public async Task ANullRequest_Throws()
	{
		var provider = new WordCompletionProvider();
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.GetCompletionItemsAsync(null!));
	}

	[TestMethod]
	public async Task TheScan_RunsOffTheCallingThread_AndTheListOfOtherDocumentsIsReadOnIt()
	{
		int callingThread = -1;
		int otherDocumentsThread = -1;

		var options = new WordCompletionOptions
		{
			GetOtherDocumentTexts = () =>
			{
				otherDocumentsThread = Environment.CurrentManagedThreadId;
				return ["elsewhere_word"];
			},
		};

		var snapshot = new ThreadRecordingSnapshot("snapshot_word\n");
		var request = new CompletionRequest(TestDocumentUris.NonFile, snapshot, 14);

		// A dedicated thread that blocks on the answer cannot run the scan itself, which a pool thread that awaits could.
		IReadOnlyList<CompletionItem> items = await Task.Factory.StartNew(
			function: () =>
			{
				callingThread = Environment.CurrentManagedThreadId;
				return new WordCompletionProvider(options).GetCompletionItemsAsync(request).GetAwaiter().GetResult();
			},

			cancellationToken: CancellationToken.None,
			creationOptions: TaskCreationOptions.LongRunning,
			scheduler: TaskScheduler.Default
		);

		Assert.AreEqual(callingThread, otherDocumentsThread, "The host's callback may need the thread that owns the editor.");
		Assert.AreNotEqual(callingThread, snapshot.ReadThread, "The scan of the document would hold the caller for the length of a large text.");
		Assert.AreSequenceEqual(["snapshot_word", "elsewhere_word"], [.. items.Select(item => item.Label)]);
	}

	[TestMethod]
	public async Task TheListOfOtherDocuments_IsReadOnTheCallingThread()
	{
		int callingThread = -1;

		var list = new ThreadRecordingList(["elsewhere_word"]);
		var provider = new WordCompletionProvider(new WordCompletionOptions { GetOtherDocumentTexts = () => list });
		var request = new CompletionRequest(TestDocumentUris.NonFile, "snapshot_word\n", 14);

		// A host may return a live list over documents that only the calling thread may read.
		IReadOnlyList<CompletionItem> items = await Task.Factory.StartNew(
			function: () =>
			{
				callingThread = Environment.CurrentManagedThreadId;
				return provider.GetCompletionItemsAsync(request).GetAwaiter().GetResult();
			},

			cancellationToken: CancellationToken.None,
			creationOptions: TaskCreationOptions.LongRunning,
			scheduler: TaskScheduler.Default
		);

		Assert.AreSequenceEqual(["snapshot_word", "elsewhere_word"], [.. items.Select(item => item.Label)]);
		Assert.IsNotEmpty(list.ReadThreads);
		Assert.IsTrue(list.ReadThreads.All(thread => thread == callingThread), "The scan read the list on the thread pool.");
	}

	private sealed class ThreadRecordingList(string[] items) : IReadOnlyList<string>
	{
		private readonly System.Collections.Concurrent.ConcurrentQueue<int> _readThreads = new();

		internal IReadOnlyCollection<int> ReadThreads => _readThreads;

		public int Count
		{
			get
			{
				_readThreads.Enqueue(Environment.CurrentManagedThreadId);
				return items.Length;
			}
		}

		public string this[int index]
		{
			get
			{
				_readThreads.Enqueue(Environment.CurrentManagedThreadId);
				return items[index];
			}
		}

		public IEnumerator<string> GetEnumerator()
		{
			_readThreads.Enqueue(Environment.CurrentManagedThreadId);
			return ((IEnumerable<string>)items).GetEnumerator();
		}

		System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
	}

	private sealed class ThreadRecordingSnapshot(string text) : ITextSnapshot
	{
		private readonly StringTextSnapshot _inner = new(text);

		internal int ReadThread { get; private set; } = -1;

		public int TextLength => _inner.TextLength;

		public int LineCount => _inner.LineCount;

		public IReadOnlyList<ITextLine> Lines => _inner.Lines;

		public char GetCharAt(int offset) => _inner.GetCharAt(offset);

		public string GetText(int offset, int length)
		{
			ReadThread = Environment.CurrentManagedThreadId;
			return _inner.GetText(offset, length);
		}

		public ITextLine GetLineByOffset(int offset) => _inner.GetLineByOffset(offset);

		public ITextLine GetLineByNumber(int lineNumber) => _inner.GetLineByNumber(lineNumber);
	}

	[GeneratedRegex(@"[a-z]+(?:-[a-z]+)*")]
	private static partial Regex HyphenatedWord();
}

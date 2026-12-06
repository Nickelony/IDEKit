using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies the occurrences that the word highlight marks.</summary>
[TestClass]
public sealed partial class WordDocumentHighlightProviderTests
{
	private static async Task<string[]> MarkedAsync(string text, int caretOffset, WordDocumentHighlightProvider? provider = null)
	{
		provider ??= new WordDocumentHighlightProvider();

		IReadOnlyList<DocumentHighlight> highlights = await provider.GetDocumentHighlightsAsync(
			new DocumentHighlightRequest(TestDocumentUris.NonFile, text, caretOffset)
		);

		return [.. highlights.Select(highlight => $"{highlight.Range.Offset}:{highlight.Range.GetText(text)}")];
	}

	[TestMethod]
	public async Task EveryOccurrenceOfTheWordAtTheCaret_IsMarked()
	{
		const string text = "count = count + 1\nreturn count";
		Assert.AreSequenceEqual(["0:count", "8:count", "25:count"], await MarkedAsync(text, caretOffset: 2));
	}

	[TestMethod]
	public async Task TheCaretAtTheEndOfAWord_TouchesIt() =>
		Assert.AreSequenceEqual(["0:count", "6:count"], await MarkedAsync("count count", caretOffset: 5));

	[TestMethod]
	public async Task OnlyWholeWords_AreMarked() =>
		Assert.AreSequenceEqual(["0:count", "8:count"], await MarkedAsync("count   count counter recount", caretOffset: 0));

	[TestMethod]
	public async Task AWordThatTheTextHoldsOnce_MarksNothing() => Assert.IsEmpty(await MarkedAsync("alpha beta", caretOffset: 1));

	[TestMethod]
	public async Task ACaretOnNoWord_MarksNothing()
	{
		Assert.IsEmpty(await MarkedAsync("a + a", caretOffset: 2));
		Assert.IsEmpty(await MarkedAsync(string.Empty, caretOffset: 0));
	}

	[TestMethod]
	public async Task TheCase_Decides_UnlessTheProviderIgnoresIt()
	{
		const string text = "Name name NAME";

		Assert.IsEmpty(await MarkedAsync(text, caretOffset: 1));

		Assert.AreSequenceEqual(
			["0:Name", "5:name", "10:NAME"],
			await MarkedAsync(text, caretOffset: 1, new WordDocumentHighlightProvider(new WordDocumentHighlightOptions { IgnoreCase = true }))
		);
	}

	[TestMethod]
	public async Task AWordPattern_DecidesWhatAWordIs()
	{
		var provider = new WordDocumentHighlightProvider(new WordDocumentHighlightOptions { WordPattern = HyphenatedWord() });

		Assert.AreSequenceEqual(["0:my-name", "10:my-name"], await MarkedAsync("my-name + my-name", caretOffset: 4, provider));
		Assert.AreSequenceEqual(["0:my-name", "10:my-name"], await MarkedAsync("my-name + my-name", caretOffset: 17, provider));
	}

	[TestMethod]
	public void TheDefaultOptions_NameNoPatternAndTellWordsApartByCase()
	{
		Assert.IsNull(WordDocumentHighlightOptions.Default.WordPattern);
		Assert.IsFalse(WordDocumentHighlightOptions.Default.IgnoreCase);
	}

	[TestMethod]
	public async Task NoOptions_AndTheDefaultOptions_MarkTheSameWords()
	{
		const string text = "Name name Name";

		string[] withoutOptions = await MarkedAsync(text, caretOffset: 1);
		string[] withDefault = await MarkedAsync(text, caretOffset: 1, new WordDocumentHighlightProvider(WordDocumentHighlightOptions.Default));

		Assert.AreSequenceEqual(["0:Name", "10:Name"], withoutOptions);
		Assert.AreSequenceEqual(withoutOptions, withDefault);
	}

	[TestMethod]
	public async Task EveryOccurrence_IsOfTheKindText()
	{
		var provider = new WordDocumentHighlightProvider();

		IReadOnlyList<DocumentHighlight> highlights = await provider.GetDocumentHighlightsAsync(
			new DocumentHighlightRequest(TestDocumentUris.NonFile, "a a", 0)
		);

		Assert.IsTrue(highlights.All(highlight => highlight.Kind == DocumentHighlightKind.Text));
	}

	[TestMethod]
	public async Task APatternThatRunsPastItsTimeout_MarksNothing()
	{
		var provider = new WordDocumentHighlightProvider(
			new WordDocumentHighlightOptions { WordPattern = new Regex(@"(a+)+$", RegexOptions.None, TimeSpan.FromMilliseconds(20)) }
		);
		Assert.IsEmpty(await MarkedAsync(new string('a', 60) + "!", caretOffset: 3, provider));
	}

	[TestMethod]
	public async Task TheScan_RunsOnThePool_SoTheCallReturnsBeforeItEnds()
	{
		string text = "target " + string.Join(' ', Enumerable.Repeat("other", 300_000)) + " target";

		Task<IReadOnlyList<DocumentHighlight>> scan = new WordDocumentHighlightProvider().GetDocumentHighlightsAsync(
			new DocumentHighlightRequest(TestDocumentUris.NonFile, text, 1)
		);

		Assert.IsFalse(scan.IsCompleted, "The scan ran on the calling thread, which a large document would hold for the length of the scan.");
		Assert.HasCount(2, await scan);
	}

	[TestMethod]
	public void ANullRequest_ThrowsOnTheCallingThread_NotInTheReturnedTask() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new WordDocumentHighlightProvider().GetDocumentHighlightsAsync(null!));

	[TestMethod]
	public async Task ANullRequest_Throws() =>
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new WordDocumentHighlightProvider().GetDocumentHighlightsAsync(null!));

	[TestMethod]
	public async Task ACanceledToken_Cancels()
	{
		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		string text = string.Join(' ', Enumerable.Repeat("word", 5000));

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
			new WordDocumentHighlightProvider().GetDocumentHighlightsAsync(
				new DocumentHighlightRequest(TestDocumentUris.NonFile, text, 1),
				source.Token
			)
		);
	}

	[GeneratedRegex(@"[a-z]+(?:-[a-z]+)*")]
	private static partial Regex HyphenatedWord();
}

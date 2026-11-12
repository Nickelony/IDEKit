using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class CompletionRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	[DataRow(-1, DisplayName = "NegativeOffset")]
	[DataRow(5, DisplayName = "BeyondTextLength")]
	public void Constructor_CaretOffsetOutOfRange_Throws(int caretOffset) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CompletionRequest(DocumentUri, "text", caretOffset));

	[TestMethod]
	public void Constructor_CaretOffsetAtTextLength_IsAccepted()
	{
		var request = new CompletionRequest(DocumentUri, "text", 4);
		Assert.AreEqual(4, request.CaretOffset);
	}

	[TestMethod]
	public void Constructor_DefaultArguments_UseExpectedValues()
	{
		var request = new CompletionRequest(DocumentUri, "text", 2);

		Assert.AreEqual("text", request.DocumentText);
		Assert.AreEqual(2, request.CaretOffset);
		Assert.AreSame(CompletionContext.Invoked, request.Context);
	}

	[TestMethod]
	public void Constructor_ExplicitCustomTrigger_IsPreserved()
	{
		var emptyLineTrigger = CompletionContext.CreateCustom("EmptyLine");
		var request = new CompletionRequest(DocumentUri, documentText: "text", caretOffset: 0, context: emptyLineTrigger);

		Assert.AreSame(emptyLineTrigger, request.Context);
	}

	[TestMethod]
	public void Equality_ComparesAllComponents()
	{
		var wordTrigger = CompletionContext.CreateCustom("Word");
		var contextualTrigger = CompletionContext.CreateCustom("Contextual");
		var request = new CompletionRequest(DocumentUri, documentText: "text", caretOffset: 2, context: wordTrigger);

		Assert.AreEqual(
			request,
			new CompletionRequest(DocumentUri, documentText: "text", caretOffset: 2, context: CompletionContext.CreateCustom("Word"))
		);

		Assert.AreNotEqual(request, new CompletionRequest(DocumentUri, documentText: "text", caretOffset: 2, context: contextualTrigger));
		Assert.AreNotEqual(request, new CompletionRequest(DocumentUri, documentText: "text", caretOffset: 1, context: wordTrigger));
	}

	[TestMethod]
	public void Constructor_OverASnapshot_CopiesTheTextOnlyWhenItIsRead()
	{
		var snapshot = new CountingSnapshot("text");
		var request = new CompletionRequest(DocumentUri, snapshot, caretOffset: 2);

		Assert.AreSame(snapshot, request.Snapshot);
		Assert.AreEqual(0, snapshot.TextCopies);

		Assert.AreEqual("text", request.DocumentText);
		Assert.AreEqual("text", request.DocumentText);
		Assert.AreEqual(1, snapshot.TextCopies);
	}

	[TestMethod]
	public void Constructor_OverASnapshot_ValidatesTheCaretWithoutCopyingTheText()
	{
		var snapshot = new CountingSnapshot("text");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CompletionRequest(DocumentUri, snapshot, caretOffset: 5));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CompletionRequest(DocumentUri, (ITextSnapshot)null!, caretOffset: 0));
		Assert.AreEqual(0, snapshot.TextCopies);
	}

	[TestMethod]
	public void Equality_ARequestOverASnapshotAndOneOverItsText_AreEqual()
	{
		var overSnapshot = new CompletionRequest(DocumentUri, new StringTextSnapshot("text"), caretOffset: 2);
		var overText = new CompletionRequest(DocumentUri, "text", caretOffset: 2);

		Assert.AreEqual(overText, overSnapshot);
		Assert.AreEqual(overText.GetHashCode(), overSnapshot.GetHashCode());
		Assert.IsNull(overText.Snapshot);
	}

	[TestMethod]
	public void Equality_RequestsOverTheSameSnapshot_CompareAndHashWithoutCopyingTheText()
	{
		var snapshot = new CountingSnapshot("text");
		var left = new CompletionRequest(DocumentUri, snapshot, caretOffset: 2);
		var right = new CompletionRequest(DocumentUri, snapshot, caretOffset: 2);

		Assert.AreEqual(left, right);
		Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
		Assert.AreNotEqual(left, new CompletionRequest(DocumentUri, snapshot, caretOffset: 1));
		Assert.AreEqual(0, snapshot.TextCopies);
	}

	[TestMethod]
	public void Equality_RequestsOverSnapshotsOfDifferentLength_DifferWithoutCopyingTheText()
	{
		var shorter = new CountingSnapshot("text");
		var longer = new CountingSnapshot("texts");

		Assert.AreNotEqual(new CompletionRequest(DocumentUri, shorter, caretOffset: 2), new CompletionRequest(DocumentUri, longer, caretOffset: 2));
		Assert.AreNotEqual(new CompletionRequest(DocumentUri, "text", caretOffset: 2), new CompletionRequest(DocumentUri, longer, caretOffset: 2));
		Assert.AreEqual(0, shorter.TextCopies + longer.TextCopies);
	}

	[TestMethod]
	public void Equality_RequestsOverTwoSnapshotsOfTheSameText_AreEqualAndHashAlike()
	{
		var left = new CompletionRequest(DocumentUri, new CountingSnapshot("text"), caretOffset: 2);
		var right = new CompletionRequest(DocumentUri, new CountingSnapshot("text"), caretOffset: 2);

		Assert.AreEqual(left, right);
		Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
		Assert.AreNotEqual(left, new CompletionRequest(DocumentUri, new CountingSnapshot("tent"), caretOffset: 2));
	}

	[TestMethod]
	public void ToString_OverASnapshot_LeavesTheTextOutAndCopiesNothing()
	{
		var snapshot = new CountingSnapshot("secret document text");
		var request = new CompletionRequest(DocumentUri, snapshot, caretOffset: 2);

		string description = request.ToString();

		Assert.DoesNotContain("secret", description);
		Assert.Contains("CaretOffset = 2", description);
		Assert.Contains("TextLength = 20", description);
		Assert.AreEqual(0, snapshot.TextCopies);
	}

	[TestMethod]
	public void ToString_OverText_LeavesTheTextOut() =>
		Assert.DoesNotContain("secret", new CompletionRequest(DocumentUri, "secret document text", caretOffset: 2).ToString());

	private sealed class CountingSnapshot(string text) : ITextSnapshot
	{
		private readonly StringTextSnapshot _inner = new(text);

		public int TextCopies { get; private set; }

		public int TextLength => _inner.TextLength;

		public int LineCount => _inner.LineCount;

		public IReadOnlyList<ITextLine> Lines => _inner.Lines;

		public char GetCharAt(int offset) => _inner.GetCharAt(offset);

		public string GetText(int offset, int length)
		{
			TextCopies++;
			return _inner.GetText(offset, length);
		}

		public ITextLine GetLineByOffset(int offset) => _inner.GetLineByOffset(offset);

		public ITextLine GetLineByNumber(int lineNumber) => _inner.GetLineByNumber(lineNumber);
	}
}

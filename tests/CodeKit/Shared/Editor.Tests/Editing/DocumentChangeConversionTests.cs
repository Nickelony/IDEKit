#if AVALONIAEDIT
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

[TestClass]
public sealed class DocumentChangeConversionTests
{
	[TestMethod]
	public void ToTextChanges_TypedWord_IsOneChangeThatInsertsWordCharacters()
	{
		var document = new TextDocument("0123456789");
		DocumentChangeEventArgs change = Capture(document, () => document.Insert(3, "ab_9"));

		IReadOnlyList<TextChange> changes = DocumentChangeConversion.ToTextChanges(change);

		Assert.HasCount(1, changes);
		Assert.AreEqual(new TextChange(Offset: 3, RemovedLength: 0, InsertedLength: 4, InsertsWordCharacters: true), changes[0]);
	}

	[TestMethod]
	public void ToTextChanges_TypedPunctuationOrWhitespace_DoesNotInsertWordCharacters()
	{
		var document = new TextDocument("0123456789");

		Assert.IsFalse(DocumentChangeConversion.ToTextChanges(Capture(document, () => document.Insert(3, "("))).Single().InsertsWordCharacters);
		Assert.IsFalse(DocumentChangeConversion.ToTextChanges(Capture(document, () => document.Insert(3, "a b"))).Single().InsertsWordCharacters);
	}

	[TestMethod]
	public void ToTextChanges_Deletion_RemovesWithoutInserting()
	{
		var document = new TextDocument("0123456789");
		DocumentChangeEventArgs change = Capture(document, () => document.Remove(2, 3));

		Assert.AreEqual(new TextChange(Offset: 2, RemovedLength: 3, InsertedLength: 0), DocumentChangeConversion.ToTextChanges(change).Single());
	}

	[TestMethod]
	public void ToTextChanges_InsertionLongerThanAWord_StatesNoWordCharacters()
	{
		var document = new TextDocument("0123456789");
		DocumentChangeEventArgs change = Capture(document, () => document.Insert(3, new string('a', 100)));

		TextChange converted = DocumentChangeConversion.ToTextChanges(change).Single();

		Assert.AreEqual(100, converted.InsertedLength);
		Assert.IsFalse(converted.InsertsWordCharacters);
	}

	[TestMethod]
	public void ToTextChanges_BatchAppliedAsOneChange_HoldsOneChangePerEntryOfTheMap()
	{
		var document = new TextDocument("0123456789");

		// The batch replaces "1" with "ab" and "9" with "c" in one change; the second entry addresses the text as the first left it.
		var map = new OffsetChangeMap { new OffsetChangeMapEntry(1, 1, 2), new OffsetChangeMapEntry(10, 1, 1) };

		DocumentChangeEventArgs change = Capture(document, () => document.Replace(offset: 1, length: 9, text: "ab2345678c", offsetChangeMap: map));

		IReadOnlyList<TextChange> changes = DocumentChangeConversion.ToTextChanges(change);

		Assert.HasCount(2, changes);
		Assert.AreEqual(new TextChange(Offset: 1, RemovedLength: 1, InsertedLength: 2), changes[0]);
		Assert.AreEqual(new TextChange(Offset: 10, RemovedLength: 1, InsertedLength: 1), changes[1]);
	}

	[TestMethod]
	public void ToTextChanges_ChangeThatAVersionReplays_ConvertsLikeTheOneTheDocumentRaised()
	{
		var document = new TextDocument("0123456789");
		ITextSourceVersion before = document.Version;

		document.Insert(3, "xy");

		TextChangeEventArgs replayed = before.GetChangesTo(document.Version).Single();

		Assert.AreEqual(
			new TextChange(Offset: 3, RemovedLength: 0, InsertedLength: 2, InsertsWordCharacters: true),
			DocumentChangeConversion.ToTextChanges(replayed).Single()
		);
	}

	[TestMethod]
	public void ToTextChanges_NullChange_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => DocumentChangeConversion.ToTextChanges(null!));

	private static DocumentChangeEventArgs Capture(TextDocument document, Action edit)
	{
		DocumentChangeEventArgs? captured = null;

		void Record(object? sender, DocumentChangeEventArgs e) => captured = e;

		document.Changed += Record;

		try
		{
			edit();
		}
		finally
		{
			document.Changed -= Record;
		}

		return captured ?? throw new InvalidOperationException("The edit raised no change.");
	}
}

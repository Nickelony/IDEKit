using Nickelony.CodeKit.Editor.Editing;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class EditorChangeTrackerTests
{
	[TestMethod]
	public void Log_AfterTypingBeforeAnEdit_MapsTheEditThroughTheTyping()
	{
		TextEditor editor = TestHost.CreateEditor("0123456789");

		using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

		long since = changeTracker.ChangeTracker.Version;

		editor.Document.Insert(1, "ab");

		Assert.IsTrue(changeTracker.ChangeTracker.TryMap(Prepare(4, 3), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(6, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void Log_AfterABatchAppliedAsOneReplacement_RecordsEachOperationOfItsMap()
	{
		TextEditor editor = TestHost.CreateEditor("0123456789");

		using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

		long since = changeTracker.ChangeTracker.Version;

		// The batch changes offsets 1 and 8 in one document change, so an edit between them moves by the first operation only.
		new TextEditorEditTarget(editor).Apply(Prepare((1, 1, "ab"), (8, 1, "c")));

		Assert.IsTrue(changeTracker.ChangeTracker.TryMap(Prepare(4, 3), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(5, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void Log_AfterTheEditorTakesAnotherDocument_RefusesTheEarlierVersions()
	{
		TextEditor editor = TestHost.CreateEditor("0123456789");

		using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

		long since = changeTracker.ChangeTracker.Version;

		editor.Document = new TextDocument("other text");

		Assert.IsFalse(changeTracker.ChangeTracker.TryMap(Prepare(4, 3), since, out _));

		long afterSwap = changeTracker.ChangeTracker.Version;

		// The new document is recorded as well.
		editor.Document.Insert(0, "x");

		Assert.IsTrue(changeTracker.ChangeTracker.TryMap(Prepare(4, 3), afterSwap, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(5, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void Dispose_StopsRecordingAndIsIdempotent()
	{
		TextEditor editor = TestHost.CreateEditor("0123456789");

		var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

		changeTracker.Dispose();
		changeTracker.Dispose();

		long version = changeTracker.ChangeTracker.Version;

		editor.Document.Insert(0, "x");

		Assert.AreEqual(version, changeTracker.ChangeTracker.Version);
	}

	[TestMethod]
	public void Constructor_NullEditor_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new EditorChangeTracker(null!));

	private static PreparedTextEdits Prepare(int offset, int length) => Prepare((offset, length, "X"));

	private static PreparedTextEdits Prepare(params (int Offset, int Length, string NewText)[] edits)
	{
		TextEditOperation[] operations =
		[
			.. edits.Select((edit, index) => new TextEditOperation(new TextRange(edit.Offset, edit.Length), edit.NewText, index)),
		];

		return TextEditKernel.Prepare(operations).Edits;
	}
}

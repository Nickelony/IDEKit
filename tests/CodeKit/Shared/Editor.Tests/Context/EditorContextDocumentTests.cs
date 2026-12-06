#if AVALONIA
using Avalonia.Threading;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers what an editor gives the editor context in its binding: the text, the caret,
/// the selection with a selection across lines, the lines on screen, the members the host supplies, and the change
/// notice for the caret, the selection, the text and the scroll position.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorContextDocumentTests
{
	private static readonly DocumentUri s_uri = TestDocumentUris.Of("context.lua");

	private static string LongText(int lineCount) => string.Join("\r\n", Enumerable.Range(1, lineCount).Select(line => $"line {line}"));

	[TestMethod]
	public void Constructor_NullArgument_Throws()
	{
		TextEditor editor = TestHost.CreateEditor("one");

		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorContextDocument(null!, s_uri, () => true));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorContextDocument(editor.GetCodeEditor(), (DocumentUri)null!, () => true));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorContextDocument(editor.GetCodeEditor(), s_uri, null!));
	}

	[TestMethod]
	public void Members_CarryWhatTheHostGave()
	{
		TextEditor editor = TestHost.CreateEditor("one");

		bool isActive = false;
		bool isDirty = false;

		using var document = new EditorContextDocument(
			editor: editor.GetCodeEditor(),
			documentUri: s_uri,
			isActive: () => isActive,
			languageId: "lua",
			isDirty: () => isDirty
		);

		Assert.AreSame(s_uri, document.DocumentUri);
		Assert.AreEqual("lua", document.LanguageId);
		Assert.IsFalse(document.IsActive);
		Assert.IsFalse(document.IsDirty);

		isActive = true;
		isDirty = true;

		Assert.IsTrue(document.IsActive);
		Assert.IsTrue(document.IsDirty);
	}

	[TestMethod]
	public void DocumentUri_FromAFunction_IsReadOnEachGetSoARenameIsFollowed()
	{
		TextEditor editor = TestHost.CreateEditor("one");

		DocumentUri current = s_uri;
		int reads = 0;

		using var document = new EditorContextDocument(
			editor: editor.GetCodeEditor(),
			documentUri: () =>
			{
				reads++;
				return current;
			},
			isActive: () => true
		);

		Assert.AreEqual(0, reads, "The constructor reads nothing.");
		Assert.AreSame(s_uri, document.DocumentUri);

		DocumentUri renamed = TestDocumentUris.Of("renamed.lua");
		current = renamed;

		Assert.AreSame(renamed, document.DocumentUri);
		Assert.AreEqual(2, reads);
	}

	[TestMethod]
	public void DocumentUri_FromAFunctionThatReturnsNull_Throws()
	{
		TextEditor editor = TestHost.CreateEditor("one");

		using var document = new EditorContextDocument(editor.GetCodeEditor(), () => null!, () => true);

		Assert.ThrowsExactly<InvalidOperationException>(() => _ = document.DocumentUri);
	}

	[TestMethod]
	public void Constructor_ANullUriFunction_Throws()
	{
		TextEditor editor = TestHost.CreateEditor("one");

		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorContextDocument(editor.GetCodeEditor(), (Func<DocumentUri>)null!, () => true));
	}

	[TestMethod]
	public void IsDirty_WithoutAHostCallback_IsFalse()
	{
		TextEditor editor = TestHost.CreateEditor("one");

		using var document = new EditorContextDocument(editor.GetCodeEditor(), s_uri, () => true);

		Assert.IsFalse(document.IsDirty);
		Assert.IsNull(document.LanguageId);
	}

	[TestMethod]
	public void CaptureView_ASelectionAcrossLines_ReadsTheTextTheCaretAndTheSelection()
	{
		TextEditor editor = TestHost.CreateEditor("alpha\r\nbeta\r\ngamma");
		using var document = new EditorContextDocument(editor.GetCodeEditor(), s_uri, () => true);

		editor.Select(3, 10);

		EditorViewSnapshot view = document.CaptureView();

		Assert.AreEqual("alpha\r\nbeta\r\ngamma", view.Text);
		Assert.AreEqual(new TextRange(3, 10), view.Selection);
		Assert.AreEqual(13, view.CaretOffset);
	}

	[TestMethod]
	public void CaptureView_ACaretOnly_HasAnEmptySelectionAtTheCaret()
	{
		TextEditor editor = TestHost.CreateEditor("one two");
		using var document = new EditorContextDocument(editor.GetCodeEditor(), s_uri, () => true);

		editor.CaretOffset = 4;

		EditorViewSnapshot view = document.CaptureView();

		Assert.AreEqual(4, view.CaretOffset);
		Assert.AreEqual(0, view.Selection.Length);
	}

	[TestMethod]
	public void CaptureView_AnEditorThatWasNeverLaidOut_HasNoVisibleLines()
	{
		TextEditor editor = TestHost.CreateEditor(LongText(50));
		using var document = new EditorContextDocument(editor.GetCodeEditor(), s_uri, () => true);

		EditorViewSnapshot view = document.CaptureView();

		Assert.IsNull(view.FirstVisibleLineIndex);
		Assert.IsNull(view.LastVisibleLineIndex);
	}

	[TestMethod]
	public void CaptureView_AHostedEditor_ReportsTheLinesOnScreenAndFollowsTheScroll()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(LongText(300));

		using HostWindow _ = hostWindow;
		using var document = new EditorContextDocument(editor.GetCodeEditor(), s_uri, () => true);

		EditorViewSnapshot top = document.CaptureView();

		Assert.AreEqual(0, top.FirstVisibleLineIndex);
		Assert.IsGreaterThan(0, top.LastVisibleLineIndex!.Value);
		Assert.IsLessThan(299, top.LastVisibleLineIndex.Value);

		editor.ScrollToLine(250);
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		EditorViewSnapshot scrolled = document.CaptureView();

		Assert.IsGreaterThan(0, scrolled.FirstVisibleLineIndex!.Value);
		Assert.IsLessThanOrEqualTo(249, scrolled.FirstVisibleLineIndex.Value);
		Assert.IsGreaterThanOrEqualTo(249, scrolled.LastVisibleLineIndex!.Value);
	}

	[TestMethod]
	public void Changed_ForTheCaretTheSelectionTheTextAndTheScroll_IsRaisedForEach()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(LongText(300));

		using HostWindow _ = hostWindow;
		using var document = new EditorContextDocument(editor.GetCodeEditor(), s_uri, () => true);

		int raised = 0;

		document.Changed += (_, _) => raised++;

		editor.CaretOffset = 3;
		Assert.IsGreaterThan(0, raised, "the caret");

		raised = 0;
		editor.Select(0, 4);
		Assert.IsGreaterThan(0, raised, "the selection");

		raised = 0;
		editor.Document.Insert(0, "x");
		Assert.IsGreaterThan(0, raised, "the text");

		raised = 0;
		editor.ScrollToLine(250);
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
		Assert.IsGreaterThan(0, raised, "the scroll position");
	}

	[TestMethod]
	public void Dispose_StopsRaisingChanged_AndCanRepeat()
	{
		TextEditor editor = TestHost.CreateEditor("one two");
		var document = new EditorContextDocument(editor.GetCodeEditor(), s_uri, () => true);
		int raised = 0;

		document.Changed += (_, _) => raised++;

		document.Dispose();
		document.Dispose();

		editor.CaretOffset = 3;
		editor.Select(0, 2);
		editor.Document.Insert(0, "x");

		Assert.AreEqual(0, raised);
	}
}

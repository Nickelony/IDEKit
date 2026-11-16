using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Verifies that the source reports the range of the pinned diagnostic as the selection
/// wherever the caret is, reports none while nothing is pinned, and unpins the diagnostic when the text
/// it addresses changes.
/// </summary>
[TestClass]
public sealed class DiagnosticEditorContextSourceTests
{
	private const string Text = "one\ntwo\nthree";

	private static readonly Diagnostic s_second = new(DiagnosticSeverity.Warning, "Second line", new TextRange(4, 3));

	[TestMethod]
	public void Capture_WithoutAPinnedDiagnostic_ReportsNothing()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new DiagnosticEditorContextSource(editor);

		Assert.IsNull(source.Capture());
		Assert.IsNull(source.CaretLineNumber);
	}

	[TestMethod]
	public void Capture_PinnedDiagnostic_ReportsItsRangeAndItsLineWhereverTheCaretIs()
	{
		var editor = new FakeBufferCodeEditor(Text) { CaretOffset = 0 };

		using var source = new DiagnosticEditorContextSource(editor);

		source.Pin(s_second);

		CodeActionEditorContext? selection = source.Capture();

		Assert.IsNotNull(selection);
		Assert.AreEqual(new TextRange(4, 3), selection.Range);
		Assert.AreEqual(4, selection.CaretOffset);
		Assert.AreEqual(Text, selection.GetText());
		Assert.AreEqual(2, source.CaretLineNumber);
	}

	[TestMethod]
	public void Capture_PinnedDiagnosticPastTheText_ReportsNothing()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new DiagnosticEditorContextSource(editor);

		source.Pin(new Diagnostic(DiagnosticSeverity.Error, "Past the end", new TextRange(10, 8)));

		Assert.IsNull(source.Capture());
	}

	[TestMethod]
	public void Capture_EditorWithoutADocument_ReportsNothing()
	{
		var editor = new FakeBufferCodeEditor(null);

		using var source = new DiagnosticEditorContextSource(editor);

		source.Pin(s_second);

		Assert.IsNull(source.Capture());
		Assert.IsNull(source.CaretLineNumber);
	}

	[TestMethod]
	public void Pin_DifferentDiagnostic_RaisesChangedOnce()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new DiagnosticEditorContextSource(editor);

		int changed = 0;
		source.Changed += (_, _) => changed++;

		source.Pin(s_second);
		source.Pin(new Diagnostic(DiagnosticSeverity.Warning, "Second line", new TextRange(4, 3)));

		Assert.AreEqual(1, changed);

		source.Pin(new Diagnostic(DiagnosticSeverity.Error, "Third line", new TextRange(8, 5)));

		Assert.AreEqual(2, changed);
	}

	[TestMethod]
	public void Edit_UnpinsTheDiagnosticAndRaisesChanged()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new DiagnosticEditorContextSource(editor);

		source.Pin(s_second);

		int changed = 0;
		source.Changed += (_, _) => changed++;

		editor.Edit(0, 0, "zero ");

		Assert.AreEqual(1, changed);
		Assert.IsNull(source.Diagnostic);
		Assert.IsNull(source.Capture());
	}

	[TestMethod]
	public void DocumentReplacement_UnpinsTheDiagnosticAndRaisesDocumentReplaced()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new DiagnosticEditorContextSource(editor);

		source.Pin(s_second);

		int replaced = 0;
		source.DocumentReplaced += (_, _) => replaced++;

		editor.ReplaceDocument("other\ntext");

		Assert.AreEqual(1, replaced);
		Assert.IsNull(source.Diagnostic);
	}

	[TestMethod]
	public void Dispose_StopsListeningToTheEditor()
	{
		var editor = new FakeBufferCodeEditor(Text);
		var source = new DiagnosticEditorContextSource(editor);

		source.Pin(s_second);

		int changed = 0;
		int replaced = 0;

		source.Changed += (_, _) => changed++;
		source.DocumentReplaced += (_, _) => replaced++;

		source.Dispose();

		editor.Edit(0, 0, "zero ");
		editor.ReplaceDocument("other");

		Assert.AreEqual(0, changed);
		Assert.AreEqual(0, replaced);
	}
}

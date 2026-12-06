using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class CodeEditorWorkspaceEditExtensionsTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("edit-test.lua");

	[TestMethod]
	public void ApplyDocumentEdits_AppliesTheEditsOfTheNamedDocument_AsOneUndoStep()
	{
		TextEditor editor = TestHost.CreateEditor("local a = 1\nprint(a)");
		editor.Document.UndoStack.ClearAll();

		var edit = new WorkspaceEdit([
			new TextDocumentEdit(
				DocumentUri,
				[EditAt(line: 0, start: 6, end: 7, newText: "count"), EditAt(line: 1, start: 6, end: 7, newText: "count")]
			),

			new TextDocumentEdit(TestDocumentUris.Of("other.lua"), [EditAt(line: 0, start: 0, end: 0, newText: "-- not this file\n")]),
		]);

		Assert.AreEqual(TextEditConversionOutcome.Converted, editor.GetCodeEditor().ApplyDocumentEdits(edit, DocumentUri));
		Assert.AreEqual("local count = 1\nprint(count)", editor.Text);

		editor.Undo();
		Assert.AreEqual("local a = 1\nprint(a)", editor.Text);
	}

	[TestMethod]
	public void ApplyDocumentEdits_AnEditThatSpellsTheDocumentAnotherWay_AppliesUnderAPolicyThatIdentifiesTheSpellings()
	{
		TextEditor editor = TestHost.CreateEditor("local a = 1");

		string path = Path.Combine(Path.GetTempPath(), "edit-test", "Script.lua");

		DocumentUri document = DocumentUri.FromLocalPath(path);
		DocumentUri otherSpelling = DocumentUri.FromLocalPath(path.ToUpperInvariant());

		var edit = new WorkspaceEdit([new TextDocumentEdit(otherSpelling, [EditAt(line: 0, start: 6, end: 7, newText: "count")])]);

		var caseSensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive };
		var caseInsensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };

		Assert.AreEqual(TextEditConversionOutcome.Converted, editor.GetCodeEditor().ApplyDocumentEdits(edit, document, identityPolicy: caseSensitive));
		Assert.AreEqual("local a = 1", editor.Text);

		Assert.AreEqual(TextEditConversionOutcome.Converted, editor.GetCodeEditor().ApplyDocumentEdits(edit, document, identityPolicy: caseInsensitive));
		Assert.AreEqual("local count = 1", editor.Text);
	}

	[TestMethod]
	public void ApplyDocumentEdits_OverlappingEdits_ChangeNothing()
	{
		TextEditor editor = TestHost.CreateEditor("local a = 1");

		var edit = new WorkspaceEdit([
			new TextDocumentEdit(DocumentUri, [EditAt(line: 0, start: 0, end: 5, newText: "x"), EditAt(line: 0, start: 3, end: 8, newText: "y")]),
		]);

		Assert.AreEqual(TextEditConversionOutcome.Conflict, editor.GetCodeEditor().ApplyDocumentEdits(edit, DocumentUri));
		Assert.AreEqual("local a = 1", editor.Text);
	}

	[TestMethod]
	public void ApplyDocumentEdits_NoEditForTheDocument_LeavesTheTextAlone()
	{
		TextEditor editor = TestHost.CreateEditor("local a = 1");

		var edit = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("other.lua"), [EditAt(line: 0, start: 0, end: 0, newText: "x")])]);

		Assert.AreEqual(TextEditConversionOutcome.Converted, editor.GetCodeEditor().ApplyDocumentEdits(edit, DocumentUri));
		Assert.AreEqual("local a = 1", editor.Text);
	}

	[TestMethod]
	public void ApplyDocumentEdits_BlankDocumentUri_ThrowsArgumentException()
	{
		TextEditor editor = TestHost.CreateEditor("local a = 1");
		Assert.ThrowsExactly<ArgumentException>(() => editor.GetCodeEditor().ApplyDocumentEdits(new WorkspaceEdit([]), TestDocumentUris.Of(" ")));
	}

	private static TextEdit EditAt(int line, int start, int end, string newText) =>
		new(new TextPositionRange(new TextPosition(line, start), new TextPosition(line, end)), newText);
}

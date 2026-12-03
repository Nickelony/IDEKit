using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CodeEditorDiagnosticExtensionsTests
{
	private const string DocumentText = "first line\nsecond line\nthird line";
	private static readonly DocumentUri s_document = TestDocumentUris.Of("diagnostic-navigation.txt");

	private static DiagnosticRelatedInformation Related(DocumentUri document, TextPosition start, TextPosition end) =>
		new(document, new TextPositionRange(start, end), "declared here");

	[TestMethod]
	public void ARelatedPlaceInTheDocument_SelectsItsRangeWithoutTheCallback()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);
		bool callbackCalled = false;

		using (hostWindow)
		{
			DiagnosticRelatedInformation related = Related(s_document, new TextPosition(1, 0), new TextPosition(1, 6));

			bool navigated = editor
				.GetCodeEditor()
				.NavigateToRelatedInformation(
					s_document,
					related,

					tryNavigateToOtherDocument: _ =>
					{
						callbackCalled = true;
						return false;
					}
				);

			Assert.IsTrue(navigated);
			Assert.IsFalse(callbackCalled);

			Assert.AreEqual(
				new TextRange(DocumentText.IndexOf("second", StringComparison.Ordinal), "second".Length),
				editor.GetCodeEditor().Selection
			);
		}
	}

	[TestMethod]
	public void ARelatedPlaceInAnotherDocument_ReachesTheCallbackAndMovesNothing()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);
		DiagnosticRelatedInformation? reported = null;

		using (hostWindow)
		{
			int caretBefore = editor.CaretOffset;
			DiagnosticRelatedInformation related = Related(TestDocumentUris.Of("other.txt"), new TextPosition(0, 0), new TextPosition(0, 3));

			bool navigated = editor
				.GetCodeEditor()
				.NavigateToRelatedInformation(
					s_document,
					related,

					tryNavigateToOtherDocument: place =>
					{
						reported = place;
						return true;
					}
				);

			Assert.IsTrue(navigated);
			Assert.AreSame(related, reported);
			Assert.AreEqual(caretBefore, editor.CaretOffset);
		}
	}

	[TestMethod]
	public void ARelatedPlaceInAnotherDocument_WithoutACallback_IsNotNavigated()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);

		using (hostWindow)
		{
			DiagnosticRelatedInformation related = Related(TestDocumentUris.Of("other.txt"), new TextPosition(0, 0), new TextPosition(0, 3));
			Assert.IsFalse(editor.GetCodeEditor().NavigateToRelatedInformation(s_document, related));
		}
	}

	[TestMethod]
	public void ARelatedPlacePastTheEndOfTheText_IsClampedToTheText()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);

		using (hostWindow)
		{
			DiagnosticRelatedInformation related = Related(s_document, new TextPosition(2, 2), new TextPosition(40, 99));

			Assert.IsTrue(editor.GetCodeEditor().NavigateToRelatedInformation(s_document, related));
			Assert.AreEqual(DocumentText.Length, editor.GetCodeEditor().Selection.EndOffset);
		}
	}

	[TestMethod]
	public void ADocumentlessEditor_IsNotNavigated()
	{
		var editor = new TextEditor { Document = null };
		DiagnosticRelatedInformation related = Related(s_document, new TextPosition(0, 0), new TextPosition(0, 1));

		Assert.IsFalse(editor.GetCodeEditor().NavigateToRelatedInformation(s_document, related));
	}

	[TestMethod]
	public void ANullArgument_Throws()
	{
		DiagnosticRelatedInformation related = Related(s_document, new TextPosition(0, 0), new TextPosition(0, 1));

		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorDiagnosticExtensions.NavigateToRelatedInformation(null!, s_document, related));
		Assert.ThrowsExactly<ArgumentNullException>(() => new TextEditor().GetCodeEditor().NavigateToRelatedInformation(null!, related));
		Assert.ThrowsExactly<ArgumentNullException>(() => new TextEditor().GetCodeEditor().NavigateToRelatedInformation(s_document, null!));
	}
}

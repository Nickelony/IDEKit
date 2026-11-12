#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionInputTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using CompletionPopup = AvaloniaEdit.CodeCompletion.CompletionWindow;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionInputTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionCommitCharacterObserverTests
{
	[TestMethod]
	public void TextInput_ReadsTheActiveWindow_UntilTheObserverIsDisposed()
	{
		TextEditor editor = CreateEditor();
		int reads = 0;

		var observer = new CompletionCommitCharacterObserver(
			editor.TextArea,

			() =>
			{
				reads++;
				return null;
			},

			acceptOnCommitCharacters: true
		);

		TypeThroughInputRoute(editor, ".");

		Assert.IsGreaterThan(0, reads);

		observer.Dispose();
		reads = 0;

		TypeThroughInputRoute(editor, ".");

		Assert.AreEqual(0, reads);
	}

	[TestMethod]
	public void TunnelingTextInput_CommitCharacter_RequestsInsertionOnceAndTypesTheCharacterAfterTheCommit()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("pr");

		using (hostWindow)
		{
			(CompletionPopup window, Func<int> getRequestCount) = CreateWindowWithCommitItem(editor);

			// The window stays reachable after it closes, so a second stage that repeated the check would request the insertion again.
			using var observer = new CompletionCommitCharacterObserver(editor.TextArea, () => window, acceptOnCommitCharacters: true);

			TypeThroughInputRoute(editor, "(");

			Assert.AreEqual(1, getRequestCount());
			Assert.AreEqual("print(", editor.Text);
			Assert.AreEqual("print(".Length, editor.TextArea.Caret.Offset);
		}
	}

	[TestMethod]
	public void TunnelingTextInput_CharacterOutsideTheCommitSet_PassesThroughWithoutRequestingInsertion()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("pr");

		using (hostWindow)
		{
			(CompletionPopup window, Func<int> getRequestCount) = CreateWindowWithCommitItem(editor);

			using var observer = new CompletionCommitCharacterObserver(editor.TextArea, () => window, acceptOnCommitCharacters: true);

			TypeThroughInputRoute(editor, "n");

			Assert.AreEqual(0, getRequestCount());
			Assert.AreEqual("prn", editor.Text);

			window.Close();
		}
	}

	[TestMethod]
	public void ProgrammaticInput_BypassesTheTunnelingStage_AndDoesNotCommit()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("pr");

		using (hostWindow)
		{
			(CompletionPopup window, Func<int> getRequestCount) = CreateWindowWithCommitItem(editor);

			using var observer = new CompletionCommitCharacterObserver(editor.TextArea, () => window, acceptOnCommitCharacters: true);

			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual(0, getRequestCount());
			Assert.AreEqual("pr(", editor.Text);

			window.Close();
		}
	}

	private static (CompletionPopup Window, Func<int> GetRequestCount) CreateWindowWithCommitItem(TextEditor editor)
	{
		editor.CaretOffset = 2;

		var item = new StubCompletionData("print", commitCharacters: ["("]);
		var window = new CompletionPopup(editor.TextArea) { StartOffset = 0, EndOffset = 2 };

		window.CompletionList.CompletionData.Add(item);
		window.Show();
		window.CompletionList.SelectedItem = item;

		int requests = 0;
		window.CompletionList.InsertionRequested += (_, _) => requests++;

		return (window, () => requests);
	}
}

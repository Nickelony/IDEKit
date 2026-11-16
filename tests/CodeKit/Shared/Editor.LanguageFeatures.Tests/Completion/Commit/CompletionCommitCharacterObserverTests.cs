#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionInputTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionInputTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionCommitCharacterObserverTests
{
	[TestMethod]
	public void TextInput_ReadsTheActivePopup_UntilTheObserverIsDisposed()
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
			(CompletionPopup popup, Func<int> getRequestCount) = CreatePopupWithCommitItem(editor);

			// The popup stays reachable after it closes, so a second stage that repeated the check would request the insertion again.
			using var observer = new CompletionCommitCharacterObserver(editor.TextArea, () => popup, acceptOnCommitCharacters: true);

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
			(CompletionPopup popup, Func<int> getRequestCount) = CreatePopupWithCommitItem(editor);

			using var observer = new CompletionCommitCharacterObserver(editor.TextArea, () => popup, acceptOnCommitCharacters: true);

			TypeThroughInputRoute(editor, "n");

			Assert.AreEqual(0, getRequestCount());
			Assert.AreEqual("prn", editor.Text);

			popup.Close();
		}
	}

	[TestMethod]
	public void ProgrammaticInput_BypassesTheTunnelingStage_AndDoesNotCommit()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("pr");

		using (hostWindow)
		{
			(CompletionPopup popup, Func<int> getRequestCount) = CreatePopupWithCommitItem(editor);

			using var observer = new CompletionCommitCharacterObserver(editor.TextArea, () => popup, acceptOnCommitCharacters: true);

			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual(0, getRequestCount());
			Assert.AreEqual("pr(", editor.Text);

			popup.Close();
		}
	}

	private static (CompletionPopup Window, Func<int> GetRequestCount) CreatePopupWithCommitItem(TextEditor editor)
	{
		editor.CaretOffset = 2;

		var item = new StubCompletionData("print", commitCharacters: ["("]);
		var popup = new CompletionPopup(editor.TextArea) { StartOffset = 0, EndOffset = 2 };

		popup.CompletionList.CompletionData.Add(item);
		popup.Show();
		popup.CompletionList.SelectedItem = item;

		int requests = 0;
		popup.CompletionList.InsertionRequested += (_, _) => requests++;

		return (popup, () => requests);
	}
}

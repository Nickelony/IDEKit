using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the font of the completion list: the list draws in the system message font, and the width it is sized
/// to is measured in that font.
/// </summary>
/// <remarks>
/// The editor of each test uses a font that differs from the system message font in family and size, because a list
/// that inherited the editor's font once it is open would draw wider items than the width measured before it was shown.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionPopupFontTests
{
	[TestMethod]
	public void Open_EditorInAnotherFont_SizesTheFirstOpenLikeARefreshOfTheSameItems()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionWindowPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController(
			configureEditor: static editor => SetEditorFont(editor),
			presentation: CreatePresentation(CompletionWindowOptions.Default with { MinWidth = 1.0 })
		);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					ICompletionData[] items = [CreateItem(new string('m', 40)), CreateItem("b")];

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 0)));

					CompletionPopup popup =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					double firstOpenWidth = popup.Frame.Width;

					Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 0)));
					Assert.AreSame(popup, hosted.Presenter.ActiveWindow, "The premise: the second call refreshed the open popup in place.");

					Assert.AreEqual(firstOpenWidth, popup.Frame.Width, delta: 0.5);
				}
			}
		}
	}

	[TestMethod]
	public void Show_EditorInAnotherFont_ListDrawsItsItemsInTheFontThatWasMeasured()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionWindowPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController(configureEditor: static editor => SetEditorFont(editor));

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("alpha")], TextRange.FromBounds(0, 0)));

					CompletionPopup popup =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ListBox listBox = popup.CompletionList.ListBox;

					DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(0) is not null);

					var container = (ListBoxItem)listBox.ItemContainerGenerator.ContainerFromIndex(0);
					TextBlock label = WpfTestHost.FindVisualDescendants<TextBlock>(container).First();

					// The probe copies the font of the list box, and the item draws in the font that reaches it through the open popup.
					Assert.AreEqual(SystemFonts.MessageFontFamily, listBox.FontFamily);
					Assert.AreEqual(SystemFonts.MessageFontSize, listBox.FontSize);
					Assert.AreEqual(listBox.FontFamily, label.FontFamily);
					Assert.AreEqual(listBox.FontSize, label.FontSize);
				}
			}
		}
	}

	[TestMethod]
	public void MeasureRequiredWidth_EditorInAnotherFont_AgreesBeforeAndAfterTheShow()
	{
		(TextEditor editor, HostWindow hostWindow) = WpfTestHost.ShowHostedEditor("sample", static editor => SetEditorFont(editor));

		using (hostWindow)
		{
			var popup = new CompletionPopup(editor.TextArea);

			try
			{
				ICompletionData[] items = [CreateItem(new string('m', 40))];

				foreach (ICompletionData item in items)
					popup.CompletionList.CompletionData.Add(item);

				double beforeShow = CompletionSeam.MeasureRequiredWidth(window: popup, textArea: editor.TextArea, items, maxHeight: 300.0);

				popup.Show();
				DispatcherTestHelpers.PumpUntilIdle();

				double afterShow = CompletionSeam.MeasureRequiredWidth(window: popup, textArea: editor.TextArea, items, maxHeight: 300.0);

				Assert.AreEqual(
					expected: beforeShow,
					actual: afterShow,
					delta: 0.5,
					message: "The open popup lists its items in the font the measurement used before it was shown."
				);
			}
			finally
			{
				popup.Close();
			}
		}
	}

	private static void SetEditorFont(TextEditor editor)
	{
		editor.FontFamily = new FontFamily("Consolas");
		editor.FontSize = 24.0;
	}
}

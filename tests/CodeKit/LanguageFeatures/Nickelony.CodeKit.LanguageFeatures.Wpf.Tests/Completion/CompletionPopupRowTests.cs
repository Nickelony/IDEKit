using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the row of a completion item: it spans the list, so the description of a label-details item sits
/// at the right edge.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionPopupRowTests
{
	[TestMethod]
	public void Show_ItemWithLabelDetails_PutsTheDescriptionAtTheRightEdgeOfTheRow()
	{
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionPopupPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					var item = new CompletionItem("print")
					{
						LabelDetails = new CompletionLabelDetails { Detail = "(...)", Description = "function" },
					};

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([new CompletionItemAdapter(item)], TextRange.FromBounds(0, 0)));

					CompletionPopup popup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					ListBox listBox = popup.CompletionList.ListBox;

					DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(0) is not null);
					DispatcherTestHelpers.PumpUntilIdle();

					var container = (ListBoxItem)listBox.ItemContainerGenerator.ContainerFromIndex(0);
					TextBlock description = WpfTestHost.FindVisualDescendants<TextBlock>(container).Single(block => block.Text == "function");

					// The description ends where the content of the container ends less the room it keeps for a scroll bar, which a row that kept its natural width would not reach.
					double rightEdge = description.TranslatePoint(new Point(description.ActualWidth, 0), container).X;

					Assert.AreEqual(container.ActualWidth - container.Padding.Right - container.BorderThickness.Right - description.Margin.Right, rightEdge, delta: 1.0);
				}
			}
		}
	}

	[TestMethod]
	public void TheText_OfARow_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		using IDisposable hostStyle = TextBlockStyleTestHelpers.Install();

		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionPopupPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted = CreateHostedEditorController();

		using (hosted.HostWindow)
		using (hosted.Completion)
		using (hosted.Controller)
		{
			var item = new CompletionItem("print")
			{
				LabelDetails = new CompletionLabelDetails { Detail = "(...)", Description = "function" },
			};

			Assert.IsTrue(hosted.Completion.OpenOrRefresh([new CompletionItemAdapter(item)], TextRange.FromBounds(0, 0)));

			CompletionPopup popup = hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");
			ListBox listBox = popup.CompletionList.ListBox;

			DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(0) is not null);
			DispatcherTestHelpers.PumpUntilIdle();

			var container = (ListBoxItem)listBox.ItemContainerGenerator.ContainerFromIndex(0);

			Assert.HasCount(3, WpfTestHost.FindVisualDescendants<TextBlock>(container).Where(static block => block.GetType() == typeof(TextBlock)));
			Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(container), "The label, the detail and the description take the foreground of their row.");
		}
	}
}

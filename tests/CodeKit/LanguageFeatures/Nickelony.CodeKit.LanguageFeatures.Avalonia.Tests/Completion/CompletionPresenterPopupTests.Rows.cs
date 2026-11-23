using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

public sealed partial class CompletionPresenterPopupTests
{
	[TestMethod]
	public void CompletionRow_WithLabelDetails_SpansTheWidthOfItsContainer()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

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

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([new CompletionItemAdapter(item)], TextRange.FromBounds(0, 5)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					ListBox listBox = completionPopup.CompletionList.ListBox;

					completionPopup.CompletionList.UpdateLayout();
					DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(0) is not null);
					completionPopup.CompletionList.UpdateLayout();

					var container = (ListBoxItem)listBox.ContainerFromIndex(0)!;

					Grid contentRow = container.GetVisualDescendants().OfType<Grid>().Single(grid => grid.ColumnDefinitions.Count == 3);
					TextBlock description = contentRow.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == "function");

					// The description sits at the right edge of the row less the room it keeps for a scroll bar, and the row spans the container less its padding.
					double rightEdge = description.TranslatePoint(new Point(description.Bounds.Width, 0), container)!.Value.X;

					Assert.AreEqual(container.Bounds.Width - container.Padding.Right - description.Margin.Right, rightEdge, delta: 1.0);
				}
			}
		}
	}

	[TestMethod]
	public void TheText_OfARow_IgnoresATextBlockStyleOfTheHost()
	{
		using IDisposable hostStyle = TextBlockStyleTestHelpers.Install();

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		using (hosted.Completion)
		using (hosted.Controller)
		{
			var item = new CompletionItem("print")
			{
				LabelDetails = new CompletionLabelDetails { Detail = "(...)", Description = "function" },
			};

			Assert.IsTrue(hosted.Completion.OpenOrRefresh([new CompletionItemAdapter(item)], TextRange.FromBounds(0, 5)));

			CompletionPopup completionPopup =
				hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

			ListBox listBox = completionPopup.CompletionList.ListBox;

			completionPopup.CompletionList.UpdateLayout();
			DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(0) is not null);
			completionPopup.CompletionList.UpdateLayout();

			var container = (ListBoxItem)listBox.ContainerFromIndex(0)!;

			Assert.HasCount(3, container.GetVisualDescendants().OfType<TextBlock>());
			Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(container), "The label, the detail and the description take the foreground of their row.");
		}
	}
}

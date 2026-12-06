using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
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
	public void CompletionRow_UnderThePointer_KeepsTheHoverOfTheTheme_WhileNoHostDefinesTheHoverKey()
	{
		WithRow(
			configureHost: null,

			assert: (container, presenter) =>
			{
				var classes = (IPseudoClasses)container.Classes;
				Color? atRest = ColorOf(presenter);

				classes.Set(":pointerover", true);

				// The key has no value, so the style of the key is off and the hover of the theme stays.
				Assert.IsNotNull(ColorOf(presenter));
				Assert.AreNotEqual(atRest, ColorOf(presenter));
			}
		);
	}

	[TestMethod]
	public void CompletionRow_UnderThePointer_TakesTheHoverKeyOverTheHoverOfTheTheme_UnlessItIsSelected()
	{
		var hover = new SolidColorBrush(Color.FromRgb(0x2A, 0x2D, 0x2E));

		WithRow(
			configureHost: host => host.Resources[LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover] = hover,

			assert: (container, presenter) =>
			{
				var classes = (IPseudoClasses)container.Classes;

				Assert.AreNotEqual(hover.Color, ColorOf(presenter));

				classes.Set(":pointerover", true);

				Assert.AreEqual(hover.Color, ColorOf(presenter));

				// The selection of the row is drawn by the theme of the list, so the hover leaves a selected row alone.
				classes.Set(":selected", true);

				Assert.AreNotEqual(hover.Color, ColorOf(presenter));

				classes.Set(":selected", false);
				classes.Set(":pointerover", false);

				Assert.AreNotEqual(hover.Color, ColorOf(presenter));
			}
		);
	}

	[TestMethod]
	public void CompletionRow_UnderThePointer_FollowsAHoverKeyThatAHostDefinesAndRemovesWhileThePopupIsOpen()
	{
		var hover = new SolidColorBrush(Color.FromRgb(0x2A, 0x2D, 0x2E));
		HostWindow? host = null;

		WithRow(
			configureHost: window => host = window,

			assert: (container, presenter) =>
			{
				HostWindow window = host ?? throw new InvalidOperationException("The host window was not configured.");

				((IPseudoClasses)container.Classes).Set(":pointerover", true);

				Color? themeHover = ColorOf(presenter);

				Assert.IsNotNull(themeHover);
				Assert.AreNotEqual(hover.Color, themeHover);

				// A host that swaps resource dictionaries to change its theme raises no change of the theme variant, and the popup follows it too.
				window.Resources[LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover] = hover;

				Assert.AreEqual(hover.Color, ColorOf(presenter));

				// A style that reads a key that is gone would set a null brush over the hover of the theme, so the popup turns the style off.
				window.Resources.Remove(LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover);

				Assert.AreEqual(themeHover, ColorOf(presenter));
			}
		);
	}

	// The style makes an immutable copy of the brush, so the rows are compared by color.
	private static Color? ColorOf(ContentPresenter presenter) => (presenter.Background as ISolidColorBrush)?.Color;

	// Opens a popup with one row and gives the container of the row and its template presenter, where the theme draws the hover.
	private static void WithRow(Action<HostWindow>? configureHost, Action<ListBoxItem, ContentPresenter> assert)
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					configureHost?.Invoke(hosted.HostWindow);

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([new CompletionItemAdapter(new CompletionItem("print"))], TextRange.FromBounds(0, 5)));

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					ListBox listBox = completionPopup.CompletionList.ListBox;

					completionPopup.CompletionList.UpdateLayout();
					DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(0) is not null);
					completionPopup.CompletionList.UpdateLayout();

					var container = (ListBoxItem)listBox.ContainerFromIndex(0)!;

					ContentPresenter presenter = container
						.GetVisualDescendants()
						.OfType<ContentPresenter>()
						.First(candidate => candidate.Name == "PART_ContentPresenter");

					assert(container, presenter);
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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;

using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers the foreground of the text of a completion row: it follows the list item that holds it, also for the rows that
/// are realized after the list scrolled.
/// </summary>
[STATestClass]
public sealed class CompletionPopupRowForegroundTests
{
	private static readonly Color s_itemColor = Color.FromRgb(0xDC, 0xDC, 0xDC);

	[TestMethod]
	public void TheText_OfEveryRow_FollowsTheForegroundOfItsItem_WhileTheListScrolls() =>
		AssertRowsFollowTheirItems();

	[TestMethod]
	public void TheText_OfEveryRow_FollowsTheForegroundOfItsItem_UnderAnImplicitTextBlockStyle()
	{
		using IDisposable hostStyle = TextBlockStyleTestHelpers.Install();

		AssertRowsFollowTheirItems();
	}

	private static void AssertRowsFollowTheirItems()
	{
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
			// A row with details is a cached element that the list moves between containers while it scrolls, and a plain row is the text of the item.
			CompletionItemAdapter[] items =
			[
				.. Enumerable
					.Range(0, 120)
					.Select(index => new CompletionItemAdapter(
						index % 3 == 0
							? new CompletionItem($"item{index:000}")
							: new CompletionItem($"item{index:000}") { LabelDetails = new CompletionLabelDetails { Detail = "(...)", Description = "function" } }
					)),
			];

			Assert.IsTrue(hosted.Completion.OpenOrRefresh(items, TextRange.FromBounds(0, 0)));

			CompletionPopup popup = hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");
			ListBox listBox = popup.CompletionList.ListBox;

			// The list carries a foreground that differs from the default of the text, so a row that falls back to the default shows.
			listBox.Foreground = new SolidColorBrush(s_itemColor);
			popup.CompletionList.UpdateLayout();

			DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(0) is not null);
			popup.CompletionList.UpdateLayout();

			ScrollViewer scroll = popup.CompletionList.ScrollViewer ?? throw new InvalidOperationException("The list has no scroll viewer.");
			double page = Math.Max(1.0, scroll.Viewport.Height);
			int checkedRows = 0;
			List<string> failures = [];

			Assert.IsGreaterThan(page * 3.0, scroll.Extent.Height, "The list holds more than a few pages.");

			for (double offset = 0.0; offset < scroll.Extent.Height - page; offset += page)
			{
				scroll.Offset = new Vector(0.0, offset);
				popup.CompletionList.UpdateLayout();
				DispatcherTestHelpers.PumpUntilIdle();
				popup.CompletionList.UpdateLayout();

				foreach (TextBlock text in listBox.GetVisualDescendants().OfType<TextBlock>().Where(static block => !string.IsNullOrEmpty(block.Text)))
				{
					if (text.GetVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() is not { } container)
						continue;

					checkedRows++;

					if (container.Foreground is not ISolidColorBrush { Color: var itemColor } || itemColor != s_itemColor)
						failures.Add($"offset {offset}: the item of '{text.Text}' lost its foreground: {container.Foreground}");
					else if (text.Foreground is not ISolidColorBrush { Color: var textColor } || textColor != itemColor)
						failures.Add($"offset {offset}: '{text.Text}' draws {text.Foreground}, its item {container.Foreground}");
				}
			}

			Assert.IsGreaterThan(items.Length, checkedRows, "Every page showed its rows.");
			Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(5)));
		}
	}
}

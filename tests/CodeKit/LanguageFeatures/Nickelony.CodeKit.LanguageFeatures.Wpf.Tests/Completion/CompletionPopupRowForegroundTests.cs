using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;

using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the foreground and the font of the text of a completion row: they follow the list item and the list that hold it, also
/// for the rows that are realized after the list scrolled and for the selected row.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionPopupRowForegroundTests
{
	private static readonly Color s_itemColor = Color.FromRgb(0xDC, 0xDC, 0xDC);
	private static readonly Color s_hostColor = Color.FromRgb(0xFF, 0x00, 0xFF);

	[TestMethod]
	public void TheText_OfEveryRow_FollowsTheForegroundOfItsItem_WhileTheListScrolls() =>
		AssertRowsFollowTheirItems(implicitTextBlockStyle: false);

	[TestMethod]
	public void TheText_OfEveryRow_FollowsTheForegroundOfItsItem_UnderAnImplicitTextBlockStyle() =>
		AssertRowsFollowTheirItems(implicitTextBlockStyle: true);

	private static void AssertRowsFollowTheirItems(bool implicitTextBlockStyle)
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

			if (implicitTextBlockStyle)
			{
				// The popup does not sit below the host window in the tree, so the style goes where the popup looks, as the application resources of a host do.
				var hostStyle = new Style(typeof(TextBlock));

				hostStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(s_hostColor)));
				hostStyle.Setters.Add(new Setter(TextBlock.FontSizeProperty, 30.0));
				hostStyle.Setters.Add(new Setter(TextBlock.FontFamilyProperty, new FontFamily("Courier New")));
				popup.Frame.Resources.Add(typeof(TextBlock), hostStyle);
			}

			// The list carries a foreground that differs from the default of the text, so a row that falls back to the default shows.
			listBox.Foreground = new SolidColorBrush(s_itemColor);

			DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(0) is not null);
			DispatcherTestHelpers.PumpUntilIdle();

			ScrollViewer scroll = WpfTestHost.FindVisualDescendants<ScrollViewer>(listBox).First();

			int page = Math.Max(1, (int)scroll.ViewportHeight);
			int checkedRows = 0;

			List<string> failures = [];

			Assert.IsGreaterThan(page * 3, items.Length, "The list holds more than a few pages.");

			for (int offset = 0; offset < items.Length - page; offset += page)
			{
				scroll.ScrollToVerticalOffset(offset);
				popup.Frame.UpdateLayout();
				DispatcherTestHelpers.PumpUntilIdle();

				// An implicit style of the application reaches a text block that inherits its foreground, which the tests of a WPF library cannot install.
				// A text block that opts out of implicit styles does not take it.
				foreach (TextBlock offender in TextBlockStyleTestHelpers.Offenders(listBox))
					failures.Add($"offset {offset}: '{offender.Text}' takes the foreground of an implicit TextBlock style");

				checkedRows += CheckRows(root: listBox, where: $"offset {offset}", failures, requireItemColor: true);
			}

			// The selected row is the one whose item carries another foreground, which the list item style sets.
			popup.CompletionList.SelectedItem = items[100];
			listBox.ScrollIntoView(items[100]);
			popup.Frame.UpdateLayout();
			DispatcherTestHelpers.PumpUntilIdle();

			var selected = listBox.ItemContainerGenerator.ContainerFromItem(items[100]) as ListBoxItem ?? throw new InvalidOperationException("The item to select is not realized.");

			Assert.IsTrue(selected.IsSelected, "The item to select is selected.");
			Assert.AreNotEqual(s_itemColor, (selected.Foreground as SolidColorBrush)?.Color, "The selected item carries a foreground of its own.");

			List<string> selectedFailures = [];
			int selectedRows = CheckRows(root: selected, where: "the selected row", failures: selectedFailures, requireItemColor: false);

			Assert.IsGreaterThan(0, selectedRows, "The selected row shows its text.");
			Assert.IsEmpty(selectedFailures, string.Join(Environment.NewLine, selectedFailures.Take(5)));
			Assert.IsGreaterThan(items.Length, checkedRows, "Every page showed its rows.");
			Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(5)));
		}
	}

	// Compares the foreground and the font of every text below the root with the item and the list that hold it, and returns the number of texts.
	private static int CheckRows(DependencyObject root, string where, List<string> failures, bool requireItemColor)
	{
		int count = 0;

		foreach (TextBlock text in WpfTestHost.FindVisualDescendants<TextBlock>(root).Where(static block => !string.IsNullOrEmpty(block.Text)))
		{
			if (ItemOf(text) is not { } container)
				continue;

			count++;

			ListBox list = (ListBox)ItemsControl.ItemsControlFromItemContainer(container);

			if (requireItemColor && (container.Foreground is not SolidColorBrush { Color: var expected } || expected != s_itemColor))
				failures.Add($"{where}: the item of '{text.Text}' lost its foreground: {container.Foreground}");
			else if (text.Foreground is not SolidColorBrush { Color: var drawn } || container.Foreground is not SolidColorBrush { Color: var itemColor } || drawn != itemColor)
				failures.Add($"{where}: '{text.Text}' draws {text.Foreground}, its item {container.Foreground}");

			if (text.FontSize != list.FontSize || !Equals(text.FontFamily, list.FontFamily))
				failures.Add($"{where}: '{text.Text}' draws {text.FontFamily} {text.FontSize}, its list {list.FontFamily} {list.FontSize}");
		}

		return count;
	}

	private static ListBoxItem? ItemOf(DependencyObject element)
	{
		for (DependencyObject? parent = element; parent is not null; parent = VisualTreeHelper.GetParent(parent))
		{
			if (parent is ListBoxItem item)
				return item;
		}

		return null;
	}
}

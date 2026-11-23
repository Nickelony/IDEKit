using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using PointerClickArgs = Avalonia.Input.PointerReleasedEventArgs;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;
using System.Windows.Controls;
using PointerClickArgs = System.Windows.Input.MouseButtonEventArgs;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA
/// <summary>
/// Selects items in a completion popup: the clicked item, the best match for the typed word,
/// and the provider-preselected item.
/// </summary>
internal static class CompletionListSelection
{
	// A query that cannot match a completion item; it invalidates the completion list's memoized query (see ResetFilter).
	private const string FilterResetQuery = "\0";

	/// <summary>Selects the item a click landed on and scrolls it into view.</summary>
	/// <param name="listBox">The completion-list list box that received the click.</param>
	/// <param name="e">The click event.</param>
	/// <returns><see langword="true"/> when the click landed on an item; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The completion list keeps the text area's keyboard focus, so the click selects the item explicitly;
	/// selecting a different item raises SelectionChanged, which schedules the tooltip update.
	/// </remarks>
	internal static bool SelectClickedItem(ListBox listBox, PointerClickArgs e)
	{
		object? item = CompletionSeam.FindClickedItem(listBox, e);

		if (item is null)
			return false;

		if (!ReferenceEquals(listBox.SelectedItem, item))
			listBox.SelectedItem = item;

		listBox.ScrollIntoView(item);

		return true;
	}

	/// <summary>Replaces the items of the popup's list.</summary>
	/// <param name="completionPopup">The popup whose list receives the items.</param>
	/// <param name="items">The items the list shows afterwards.</param>
	internal static void ReplaceItems(CompletionPopup completionPopup, ICompletionData[] items)
	{
		IList<ICompletionData> completionData = completionPopup.CompletionList.CompletionData;
		completionData.Clear();

		foreach (ICompletionData item in items)
			completionData.Add(item);

		CompletionSeam.RefreshItems(completionPopup);
	}

	/// <summary>Selects the best match for the typed word and applies the provider's preselection.</summary>
	/// <param name="completionPopup">The popup whose list is selected.</param>
	/// <param name="textArea">The text area whose document holds the typed word.</param>
	/// <param name="isListUnfiltered">
	/// Whether the engine leaves the items the kernel kept in the list, so an item that its own match rejects
	/// is listed unselected.
	/// </param>
	internal static void SelectInitialItem(CompletionPopup completionPopup, TextArea textArea, bool isListUnfiltered)
	{
		completionPopup.CompletionList.SelectItem(GetQuery(completionPopup, textArea));
		SelectFirstItemWhenNoneIsSelected(completionPopup, isListUnfiltered);
		ApplyPreselection(completionPopup);
	}

	/// <summary>Selects the best match when the list has none selected and tells whether one is.</summary>
	/// <param name="completionPopup">The popup whose list is selected.</param>
	/// <param name="textArea">The text area whose document holds the typed word.</param>
	/// <returns><see langword="true"/> when an item is selected; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The presenter selects the initial item after the popup opened, so a key that arrives in between finds the list
	/// without a selection although it holds a best match. The key selects it first instead of committing nothing.
	/// </remarks>
	internal static bool EnsureSelection(CompletionPopup completionPopup, TextArea textArea)
	{
		CompletionList completionList = completionPopup.CompletionList;

		if (completionList.SelectedItem is null)
		{
			SelectInitialItem(completionPopup, textArea, isListUnfiltered: !completionList.IsFiltering);
			CompletionSeam.ApplyPendingSelection(completionPopup, GetQuery(completionPopup, textArea));
		}

		return completionList.SelectedItem is not null;
	}

	/// <summary>
	/// Re-filters the list against the typed word after its item set was replaced,
	/// then applies the provider's preselection.
	/// </summary>
	/// <param name="completionPopup">The popup whose list is refreshed.</param>
	/// <param name="textArea">The text area whose document holds the typed word.</param>
	/// <param name="isListUnfiltered">
	/// Whether the engine leaves the items the kernel kept in the list, so an item that its own match rejects
	/// is listed unselected.
	/// </param>
	/// <remarks>
	/// The completion list memoizes the query
	/// it last applied, returns early for the same one, and filters from the item view it held when that query ran.
	/// A refresh that replaced the item set under an unchanged query would therefore early-return and keep
	/// the previous items visible. The reset query - a NUL, which no completion label contains, so it can neither match
	/// an item nor extend the memoized query - invalidates that memo, and the real query then re-filters
	/// the replaced items. Both behaviors are the engine's own, not a documented contract: re-check the sequence
	/// against the engine source.
	/// </remarks>
	internal static void RefreshFilter(CompletionPopup completionPopup, TextArea textArea, bool isListUnfiltered)
	{
		CompletionList completionList = completionPopup.CompletionList;
		string query = GetQuery(completionPopup, textArea);

		completionList.SelectItem(FilterResetQuery);
		completionList.SelectItem(query);

		SelectFirstItemWhenNoneIsSelected(completionPopup, isListUnfiltered);
		ApplyPreselection(completionPopup);
	}

	// The engine selects an item only when its own match accepts it. A list it does not filter can hold items it rejects, such as a subsequence
	// match, and then the kernel's order is the only ranking, so its first item is the selection.
	private static void SelectFirstItemWhenNoneIsSelected(CompletionPopup completionPopup, bool isListUnfiltered)
	{
		ListBox listBox = completionPopup.CompletionList.ListBox;

		if (!isListUnfiltered || listBox.SelectedItem is not null || listBox.Items.Count == 0)
			return;

		if (listBox.Items[0] is not ICompletionData firstItem)
			return;

		listBox.SelectedItem = firstItem;
		completionPopup.CompletionList.ScrollIntoView(firstItem);
	}

	// A provider may mark one item as preselected (LSP's "preselect"). A surviving marked item becomes the selection, because it is the server's explicit
	// answer, and without one the engine's best match stays selected. The hint is re-applied on an in-place refresh too, because a replaced item set
	// cannot carry the prior selection.
	private static void ApplyPreselection(CompletionPopup completionPopup)
	{
		ItemCollection items = completionPopup.CompletionList.ListBox.Items;

		for (int index = 0; index < items.Count; index++)
		{
			if (items[index] is not ICompletionData completionItem)
				continue;

			// The flag is read through ICompletionPreselection, so the default adapter and custom host data follow the same policy.
			if (completionItem is not ICompletionPreselection { IsPreselected: true })
				continue;

			completionPopup.CompletionList.ListBox.SelectedItem = completionItem;

			// The engine's selected-item setter does not scroll, so the item is scrolled into view explicitly.
			completionPopup.CompletionList.ScrollIntoView(completionItem);

			return;
		}
	}

	private static string GetQuery(CompletionPopup completionPopup, TextArea textArea)
	{
		// A detached document has no text to query, so the query is empty; otherwise, both offsets are
		// clamped to the current document so an edit between the popup update and this query cannot
		// produce an out-of-range read.
		TextDocument? document = textArea.Document;

		if (document is null)
			return string.Empty;

		int startOffset = document.ClampOffset(completionPopup.StartOffset);
		int endOffset = Math.Max(startOffset, document.ClampOffset(completionPopup.EndOffset));

		return endOffset > startOffset ? document.GetText(startOffset, endOffset - startOffset) : string.Empty;
	}
}

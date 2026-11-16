using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIA
using Avalonia.Controls;
using AvaloniaEdit.CodeCompletion;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using System.Windows.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Chooses the items that size a completion window and clamps the measured width to the configured limits.
/// </summary>
/// <remarks>
/// The width comes from <see cref="CompletionSeam.MeasureRequiredWidth"/>, which lays the items
/// out under the template, the font and the chrome of the window itself. A list shows only the rows that are visible,
/// and laying out every item of a long list costs a template instance each. The measurement therefore covers
/// the <see cref="MaxMeasuredItemCount"/> items with the longest display text, because a label and a detail
/// that are longer are almost always wider. A short list is measured whole.
/// </remarks>
internal static class CompletionWindowSizing
{
	/// <summary>The largest number of items that one measurement lays out.</summary>
	internal const int MaxMeasuredItemCount = 32;

	/// <summary>
	/// Selects the items whose display text is longest, so the measurement covers the items that are most likely
	/// the widest.
	/// </summary>
	/// <param name="items">The items of the window.</param>
	/// <param name="getDisplayInfo">An optional callback that supplies the display text and detail of an item.</param>
	/// <param name="maxCount">The largest number of items to select.</param>
	/// <returns>
	/// <paramref name="items"/> itself when it holds
	/// at most <paramref name="maxCount"/> items; otherwise, the items with the longest display text,
	/// in the order of <paramref name="items"/>, where an earlier item wins a tie.
	/// </returns>
	/// <remarks>
	/// The display text of an item is the length of its label plus the length
	/// of its detail. Without a callback, the label is the displayed content (a text block resolves to its text
	/// when it carries any) and falls back to the item's filter text when the content cannot be read as text.
	/// Selecting reads each item once, so the cost grows linearly with the number of items.
	/// </remarks>
	internal static ICompletionData[] SelectWidestItems(
		ICompletionData[] items,
		Func<ICompletionData, (string Text, string? Detail)>? getDisplayInfo,
		int maxCount = MaxMeasuredItemCount
	)
	{
		if (items.Length <= maxCount)
			return items;

		var widest = new List<(int Length, int Index)>(maxCount + 1);

		for (int index = 0; index < items.Length; index++)
		{
			int length = GetDisplayLength(items[index], getDisplayInfo);

			if (widest.Count == maxCount && length <= widest[^1].Length)
				continue;

			int position = widest.Count;

			while (position > 0 && widest[position - 1].Length < length)
				position--;

			widest.Insert(position, (length, index));

			if (widest.Count > maxCount)
				widest.RemoveAt(maxCount);
		}

		widest.Sort(static (left, right) => left.Index.CompareTo(right.Index));

		var selected = new ICompletionData[widest.Count];

		for (int selectedIndex = 0; selectedIndex < selected.Length; selectedIndex++)
			selected[selectedIndex] = items[widest[selectedIndex].Index];

		return selected;
	}

	/// <summary>Clamps a measured window width to the width limits of the options.</summary>
	/// <param name="measuredWidth">The width that the measurement reported.</param>
	/// <param name="options">The options that hold the limits.</param>
	/// <returns>
	/// The window width, no smaller than <see cref="CompletionWindowOptions.MinWidth"/> and no larger
	/// than <see cref="CompletionWindowOptions.MaxWidth"/>.
	/// </returns>
	internal static double ClampWidth(double measuredWidth, CompletionWindowOptions options) =>
		Math.Min(options.MaxWidth, Math.Max(options.MinWidth, measuredWidth));

	private static int GetDisplayLength(ICompletionData completionData, Func<ICompletionData, (string Text, string? Detail)>? getDisplayInfo)
	{
		if (getDisplayInfo is null)
			return GetDisplayText(completionData).Length;

		(string text, string? detail) = getDisplayInfo(completionData);

		return text.Length + (detail?.Length ?? 0);
	}

	// The completion-data contract keeps the displayed content in Content (a string or a rich element) and the filter key in Text. The package's
	// own adapter renders a struck-through TextBlock for deprecated items, so a text-block content resolves to its text. A text block whose text
	// was set through Inlines reports an empty Text, and any other content shape cannot be read as text, so each falls back to the filter text.
	private static string GetDisplayText(ICompletionData completionData)
	{
		return completionData.Content switch
		{
			string text => text,
			TextBlock { Text: { Length: > 0 } textBlockText } => textBlockText,
			_ => completionData.Text,
		};
	}
}

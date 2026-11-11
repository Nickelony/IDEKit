namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>Orders completion items by their sort text, as the protocol defines the order of a list.</summary>
/// <remarks>
/// An item orders by <see cref="CompletionItem.SortText"/>, and by <see cref="CompletionItem.Label"/>
/// when it has none, compared ordinally. Two items with the same key order by label, so the order is total. A host that ranks by this comparer needs
/// no <see cref="CompletionItem.Priority"/> that could drift from the sort text.
/// </remarks>
public sealed class CompletionItemComparer : IComparer<CompletionItem>
{
	private CompletionItemComparer() { }

	/// <summary>The comparer that orders by sort text, falling back to the label.</summary>
	public static CompletionItemComparer BySortText { get; } = new();

	/// <inheritdoc/>
	public int Compare(CompletionItem? x, CompletionItem? y)
	{
		if (ReferenceEquals(x, y))
			return 0;

		if (x is null)
			return -1;

		if (y is null)
			return 1;

		int byKey = string.CompareOrdinal(x.SortText ?? x.Label, y.SortText ?? y.Label);

		return byKey != 0 ? byKey : string.CompareOrdinal(x.Label, y.Label);
	}
}

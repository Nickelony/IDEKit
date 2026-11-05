namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>Plans the elements of the editor snippet that an expanded completion snippet becomes, with no engine type.</summary>
/// <remarks>
/// <para>
/// The snippet inserts the expansion's text. Each tabstop other than the final one becomes a replaceable element, and every other occurrence
/// of its index becomes a mirror that inserts that element's text in place of its own. The replaceable element is the first occurrence that has text,
/// or the first occurrence when none has. The final tabstop, or the end of the text when there is none, becomes a caret element, where the caret
/// lands when the snippet ends with Enter.
/// </para>
/// <para>
/// The editor visits the replaceable elements in text order, which is not the order of their indexes, and cannot step between two that touch,
/// so an expansion with touching tabstops has no plan.
/// </para>
/// </remarks>
public static class SnippetPlanner
{
	/// <summary>Plans the snippet of an expansion.</summary>
	/// <param name="expansion">The expansion of the snippet text that the commit inserts.</param>
	/// <returns>
	/// The plan, or <see langword="null"/> when the expansion has no tabstop besides the final one. The result is also <see langword="null"/>
	/// when two placeholders overlap, because the editor's elements are flat and cannot hold a placeholder inside another. Two tabstops that touch
	/// make it <see langword="null"/> too, because the editor's Tab selects the first tabstop that starts after the caret,
	/// which is never the one that starts where the previous one ends.
	/// </returns>
	/// <exception cref="ArgumentNullException">The text or the placeholders of <paramref name="expansion"/> are <see langword="null"/>.</exception>
	public static SnippetPlan? Plan(SnippetExpansion expansion)
	{
		ArgumentNullException.ThrowIfNull(expansion.Text);
		ArgumentNullException.ThrowIfNull(expansion.Placeholders);

		string text = expansion.Text;

		List<SnippetPlaceholder> placeholders =
		[
			.. expansion.Placeholders.OrderBy(static placeholder => placeholder.Range.Offset).ThenBy(static placeholder => placeholder.Range.Length),
		];

		if (!placeholders.Exists(static placeholder => placeholder.Index != 0) || !AreSeparateWithin(placeholders, text.Length))
			return null;

		Dictionary<int, int> targetOf = FindTargets(placeholders);
		List<SnippetElementPlan> elements = [];

		bool hasCaret = false;
		int position = 0;

		// The offsets below count the text the snippet has inserted so far, which a mirror lengthens, so they differ from the expansion's.
		int inserted = 0;
		int editableEnd = -1;
		int placeholderEnd = -1;

		for (int index = 0; index < placeholders.Count; index++)
		{
			SnippetPlaceholder placeholder = placeholders[index];
			string between = text[position..placeholder.Range.Offset];

			AddText(elements, between);
			inserted += between.Length;

			string placeholderText = text.Substring(placeholder.Range.Offset, placeholder.Range.Length);
			position = placeholder.Range.EndOffset;

			if (placeholder.Index == 0)
			{
				AddText(elements, placeholderText);
				inserted += placeholderText.Length;

				if (!hasCaret)
				{
					elements.Add(new SnippetCaretPlan(MovesAfterInsertion: inserted == placeholderEnd));
					hasCaret = true;
				}

				continue;
			}

			int targetIndex = targetOf[placeholder.Index];

			if (targetIndex == index)
			{
				// The editor's Tab selects the first tabstop that starts after the caret, so a tabstop that starts where the previous one ends is unreachable.
				if (inserted == editableEnd)
					return null;

				elements.Add(new SnippetReplaceablePlan(placeholder.Index, placeholderText));

				inserted += placeholderText.Length;
				editableEnd = inserted;
			}
			else
			{
				// A mirror holds no text of its own: the editor inserts its target's text, and the target may come later in the snippet.
				elements.Add(new SnippetMirrorPlan(placeholder.Index));
				inserted += placeholders[targetIndex].Range.Length;
			}

			placeholderEnd = inserted;
		}

		AddText(elements, text[position..]);
		inserted += text.Length - position;

		if (!hasCaret)
			elements.Add(new SnippetCaretPlan(MovesAfterInsertion: inserted == placeholderEnd));

		return new SnippetPlan(elements);
	}

	// The index in the text-ordered list of each tabstop's replaceable occurrence: the first one that has text, or the first one without.
	private static Dictionary<int, int> FindTargets(List<SnippetPlaceholder> placeholders)
	{
		var targetOf = new Dictionary<int, int>();

		for (int index = 0; index < placeholders.Count; index++)
		{
			SnippetPlaceholder placeholder = placeholders[index];

			if (placeholder.Index == 0)
				continue;

			if (!targetOf.TryGetValue(placeholder.Index, out int current) || (placeholders[current].Range.IsEmpty && !placeholder.Range.IsEmpty))
				targetOf[placeholder.Index] = index;
		}

		return targetOf;
	}

	// Placeholders in text order are separate when each starts at or after the end of the one before and the last ends within the text.
	private static bool AreSeparateWithin(List<SnippetPlaceholder> placeholders, int textLength)
	{
		int end = 0;

		foreach (SnippetPlaceholder placeholder in placeholders)
		{
			if (placeholder.Range.Offset < end || !placeholder.Range.FitsWithin(textLength))
				return false;

			end = placeholder.Range.EndOffset;
		}

		return true;
	}

	private static void AddText(List<SnippetElementPlan> elements, string text)
	{
		if (text.Length > 0)
			elements.Add(new SnippetTextPlan(text));
	}
}

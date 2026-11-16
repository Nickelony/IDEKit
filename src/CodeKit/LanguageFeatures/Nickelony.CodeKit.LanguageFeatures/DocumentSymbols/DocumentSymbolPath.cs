namespace Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

/// <summary>
/// Finds the chain of nested symbols that contains an offset, as the breadcrumbs of an editor show it.
/// </summary>
public static class DocumentSymbolPath
{
	/// <summary>
	/// Returns the symbols that contain <paramref name="offset"/>, from the outermost to the innermost.
	/// </summary>
	/// <param name="symbols">The symbols of the document, with their children.</param>
	/// <param name="offset">The zero-based UTF-16 offset in the text that <paramref name="symbols"/> describe.</param>
	/// <returns>
	/// One segment per nesting level that reaches <paramref name="offset"/>, or an empty list when no symbol
	/// contains it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="symbols"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative.</exception>
	/// <remarks>
	/// <para>
	/// A symbol contains the offsets of its <see cref="DocumentSymbol.Range"/>, the end included,
	/// so a caret right behind a symbol is still inside it. A symbol without a range contains nothing, and its children
	/// are not searched.
	/// </para>
	/// <para>
	/// Where several symbols of one level contain the offset, the one that contains it before its end wins,
	/// then the shortest, then the first in provider order.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<DocumentSymbolPathSegment> Find(IReadOnlyList<DocumentSymbol> symbols, int offset)
	{
		ArgumentNullException.ThrowIfNull(symbols);
		ArgumentOutOfRangeException.ThrowIfNegative(offset);

		List<DocumentSymbolPathSegment> path = [];
		IReadOnlyList<DocumentSymbol> level = symbols;

		while (FindContaining(level, offset) is { } symbol)
		{
			path.Add(new DocumentSymbolPathSegment(symbol, level));
			level = symbol.Children;
		}

		return path;
	}

	private static DocumentSymbol? FindContaining(IReadOnlyList<DocumentSymbol> level, int offset)
	{
		DocumentSymbol? best = null;
		bool bestIsBeforeEnd = false;
		int bestLength = 0;

		foreach (DocumentSymbol symbol in level)
		{
			if (symbol.Range is not { } range || offset < range.Offset || offset > range.EndOffset)
				continue;

			bool isBeforeEnd = offset < range.EndOffset;

			bool isBetter = best is null || (isBeforeEnd && !bestIsBeforeEnd) || (isBeforeEnd == bestIsBeforeEnd && range.Length < bestLength);

			if (isBetter)
			{
				best = symbol;
				bestIsBeforeEnd = isBeforeEnd;
				bestLength = range.Length;
			}
		}

		return best;
	}
}

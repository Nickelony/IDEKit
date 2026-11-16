using System.Globalization;
using System.Windows;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>
/// Reads the string shorthand of the grid definitions in the grammar of the Avalonia 12 <c>ColumnDefinitions</c>
/// and <c>RowDefinitions</c>.
/// </summary>
internal static class GridLengthList
{
	/// <summary>Reads a list of lengths separated by whitespace, by one comma, or by both.</summary>
	/// <exception cref="FormatException">
	/// A separator is missing or repeated, the text ends in a comma, or a token is no length.
	/// </exception>
	/// <exception cref="ArgumentException">A number is negative, <c>NaN</c> or infinite.</exception>
	/// <remarks>
	/// A token is <c>Auto</c> in any case, <c>*</c> or <c>N*</c> for a star length, or a number of pixels,
	/// and the numbers use the invariant culture.
	/// </remarks>
	internal static IReadOnlyList<GridLength> Parse(string text)
	{
		List<GridLength> lengths = [];
		int index = 0;

		while (index < text.Length && char.IsWhiteSpace(text[index]))
			index++;

		while (index < text.Length)
		{
			int start = index;

			while (index < text.Length && !char.IsWhiteSpace(text[index]) && text[index] != ',')
				index++;

			if (index == start)
				throw new FormatException();

			string token = text[start..index];
			int commas = 0;

			while (index < text.Length && (text[index] == ',' || char.IsWhiteSpace(text[index])))
			{
				if (text[index] == ',' && ++commas > 1)
					throw new FormatException();

				index++;
			}

			if (commas > 0 && index >= text.Length)
				throw new FormatException();

			lengths.Add(ParseLength(token));
		}

		return lengths;
	}

	private static GridLength ParseLength(string token)
	{
		string upper = token.ToUpperInvariant();

		if (upper == "AUTO")
			return GridLength.Auto;

		if (upper.EndsWith('*'))
		{
			string factor = upper[..^1].Trim();
			return new GridLength(factor.Length > 0 ? ParseNumber(factor) : 1, GridUnitType.Star);
		}

		return new GridLength(ParseNumber(upper), GridUnitType.Pixel);
	}

	// WPF accepts a negative length where Avalonia rejects it, so the check is made here.
	private static double ParseNumber(string text)
	{
		double value = double.Parse(text, CultureInfo.InvariantCulture);
		return value < 0 ? throw new ArgumentException("A grid length is not negative.", nameof(text)) : value;
	}
}

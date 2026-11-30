using System.Globalization;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>The text rules of the numeric field: how a number is shown, which text it reads back, and which text a user may type.</summary>
/// <remarks>
/// Every call takes the culture, so the field uses the culture of its own <see cref="NumericUpDown.Culture"/> and the
/// tests use any culture without changing the one of the thread.
/// </remarks>
internal static class NumericText
{
	/// <summary>The format of a value when neither a format string nor decimal places say otherwise: up to 15 significant digits.</summary>
	internal const string GeneralFormat = "G15";

	/// <summary>
	/// The styles of the text that the field reads: white space around the number, a leading sign and a decimal separator.
	/// </summary>
	/// <remarks>
	/// Group separators and exponents are left out on purpose. A group separator read as one would turn <c>1.5</c> into
	/// <c>15</c> in a culture that groups with a period.
	/// </remarks>
	internal const NumberStyles ReadStyles =
		NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

	/// <summary>Whether a standard or custom numeric format string is one that <see cref="double.ToString(string?)"/> accepts.</summary>
	internal static bool IsValidFormat(string format)
	{
		try
		{
			_ = 0.0.ToString(format, CultureInfo.InvariantCulture);

			return true;
		}
		catch (FormatException)
		{
			return false;
		}
	}

	/// <summary>
	/// Writes a value as the field shows it: by the format string when there is one, otherwise with the decimal places when
	/// there are some, and otherwise in the general format.
	/// </summary>
	internal static string Format(double value, string? formatString, int decimalPlaces, CultureInfo culture)
	{
		string format = formatString ?? (decimalPlaces >= 0 ? string.Create(CultureInfo.InvariantCulture, $"F{decimalPlaces}") : GeneralFormat);

		return value.ToString(format, culture);
	}

	/// <summary>Reads a number from the text of a culture; <see langword="false"/> for text that is no finite number.</summary>
	internal static bool TryParse(string? text, CultureInfo culture, out double value) =>
		double.TryParse(text, ReadStyles, culture, out value) && double.IsFinite(value);

	/// <summary>
	/// Whether text may stand in the field while the user types: a number, or the start of one such as a lone sign or
	/// decimal separator.
	/// </summary>
	/// <param name="text">The text the field would hold.</param>
	/// <param name="culture">The culture whose signs and separator the text uses.</param>
	/// <param name="allowNegative">Whether a minus sign may start the text, which a range that holds no negative number refuses.</param>
	internal static bool IsAcceptableWhileTyping(string text, CultureInfo culture, bool allowNegative)
	{
		if (TryParse(text, culture, out _))
			return true;

		string trimmed = text.Trim();

		if (trimmed.Length == 0)
			return true;

		NumberFormatInfo format = culture.NumberFormat;
		string separator = format.NumberDecimalSeparator;

		// The hyphen-minus is always a sign, as the parser reads it, because a culture may write its own minus as a different character.
		string[] positive = [format.PositiveSign, "+"];
		string[] negative = [format.NegativeSign, "-"];

		if (trimmed == separator || positive.Any(sign => trimmed == sign || trimmed == sign + separator))
			return true;

		return allowNegative && negative.Any(sign => trimmed == sign || trimmed == sign + separator);
	}
}

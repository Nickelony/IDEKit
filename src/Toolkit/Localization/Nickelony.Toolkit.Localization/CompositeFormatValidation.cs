using System.Globalization;

namespace Nickelony.Toolkit.Localization;

/// <summary>
/// Validates a localizable composite format string against the arguments its call site supplies, so a wrong
/// translation is refused where it is assigned and never throws where it is formatted.
/// </summary>
public static class CompositeFormatValidation
{
	/// <summary>Returns the text when it is a composite format string that the call site can fill.</summary>
	/// <param name="value">The format to validate.</param>
	/// <param name="parameterName">The parameter or property name reported by the exception.</param>
	/// <param name="argumentCount">
	/// The number of arguments the call site formats the text with; the text may use fewer, and an index at or past
	/// this count is refused.
	/// </param>
	/// <returns><paramref name="value"/>, unchanged.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="value"/> or <paramref name="parameterName"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="argumentCount"/> is negative.</exception>
	/// <exception cref="ArgumentException">
	/// The text is no composite format string, or it names an index that the call site does not supply.
	/// </exception>
	/// <remarks>
	/// The check formats the text with that many integer arguments and the invariant culture. It catches a malformed
	/// string, an index past the count, and a format specifier that an integer rejects.
	/// </remarks>
	public static string Require(string value, string parameterName, int argumentCount)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(parameterName);

		ArgumentOutOfRangeException.ThrowIfNegative(argumentCount);

		object[] arguments = new object[argumentCount];

		Array.Fill(arguments, 0L);

		try
		{
			_ = string.Format(CultureInfo.InvariantCulture, value, arguments);
		}
		catch (FormatException exception)
		{
			throw new ArgumentException(
				$"The text is no composite format string that its call site can fill with {argumentCount} argument(s).",
				parameterName,
				exception
			);
		}

		return value;
	}
}

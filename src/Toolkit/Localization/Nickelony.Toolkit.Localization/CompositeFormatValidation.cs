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
	/// string, an index past the count, and a format specifier that an integer rejects, so a numeric specifier such as
	/// <c>{0:N0}</c> passes and a date specifier such as <c>{0:t}</c> is refused. A call site that formats a floating-point
	/// number, a date or another kind of value passes a sample of that kind to
	/// <see cref="RequireWithSamples(string, string, object?[])"/> instead.
	/// </remarks>
	public static string Require(string value, string parameterName, int argumentCount)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(parameterName);

		ArgumentOutOfRangeException.ThrowIfNegative(argumentCount);

		object[] samples = new object[argumentCount];

		Array.Fill(samples, 0L);

		return RequireWithSamples(value, parameterName, samples);
	}

	/// <summary>Returns the text when it is a composite format string that the call site can fill with the samples.</summary>
	/// <param name="value">The format to validate.</param>
	/// <param name="parameterName">The parameter or property name reported by the exception.</param>
	/// <param name="samples">
	/// One value of the kind the call site passes for each argument, in order; the text may use fewer, and an index at or
	/// past the length is refused.
	/// </param>
	/// <returns><paramref name="value"/>, unchanged.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="value"/>, <paramref name="parameterName"/> or <paramref name="samples"/> is
	/// <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The text is no composite format string, or it names an index or a format specifier that the samples do not accept.
	/// </exception>
	/// <remarks>
	/// The check formats the text with the samples and the invariant culture, so a specifier is judged by the kind of the
	/// sample: <c>{0:X}</c> passes for an integer and is refused for a floating-point number, and <c>{0:t}</c> passes for a
	/// date. A sample that is a string or a character accepts any specifier, as formatting does.
	/// </remarks>
	public static string RequireWithSamples(string value, string parameterName, params object?[] samples)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(parameterName);
		ArgumentNullException.ThrowIfNull(samples);

		try
		{
			_ = string.Format(CultureInfo.InvariantCulture, value, samples);
		}
		catch (FormatException exception)
		{
			throw new ArgumentException(
				$"The text is no composite format string that its call site can fill with {samples.Length} argument(s).",
				parameterName,
				exception
			);
		}

		return value;
	}
}

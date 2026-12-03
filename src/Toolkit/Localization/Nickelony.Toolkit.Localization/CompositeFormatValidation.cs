using System.ComponentModel;
using System.Globalization;

namespace Nickelony.Toolkit.Localization;

/// <summary>
/// Validates a localizable composite format string against the arguments its call site supplies, so a wrong
/// translation is refused where it is assigned and never throws where it is formatted.
/// </summary>
public static class CompositeFormatValidation
{
	private const string SingleSampleMessage =
		"A single character or small integer is a sample, not a count: call ValidateWithSamples to pass it as a sample, or cast it to int for a count.";

	private const string PluralCountMessage = "A single character or small integer is no count of arguments: cast it to int.";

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
	/// <see cref="ValidateWithSamples(string, string, object?[])"/> instead. A <see cref="char"/>, <see cref="byte"/>,
	/// <see cref="sbyte"/>, <see cref="short"/> or <see cref="ushort"/> is never taken as the count: the call does not
	/// compile, because it is a sample far more often than a count, so cast it to <see cref="int"/> for a count.
	/// </remarks>
	public static string Validate(string value, string parameterName, int argumentCount)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(parameterName);

		ArgumentOutOfRangeException.ThrowIfNegative(argumentCount);

		object[] samples = new object[argumentCount];

		Array.Fill(samples, 0L);

		return ValidateWithSamples(value, parameterName, samples);
	}

	/// <summary>Refuses a <see cref="char"/> as the count at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(SingleSampleMessage, error: true)]
	public static string Validate(string value, string parameterName, char argumentCount)
		=> throw new NotSupportedException(SingleSampleMessage);

	/// <summary>Refuses a <see cref="byte"/> as the count at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(SingleSampleMessage, error: true)]
	public static string Validate(string value, string parameterName, byte argumentCount)
		=> throw new NotSupportedException(SingleSampleMessage);

	/// <summary>Refuses a <see cref="sbyte"/> as the count at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(SingleSampleMessage, error: true)]
	public static string Validate(string value, string parameterName, sbyte argumentCount)
		=> throw new NotSupportedException(SingleSampleMessage);

	/// <summary>Refuses a <see cref="short"/> as the count at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(SingleSampleMessage, error: true)]
	public static string Validate(string value, string parameterName, short argumentCount)
		=> throw new NotSupportedException(SingleSampleMessage);

	/// <summary>Refuses a <see cref="ushort"/> as the count at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(SingleSampleMessage, error: true)]
	public static string Validate(string value, string parameterName, ushort argumentCount)
		=> throw new NotSupportedException(SingleSampleMessage);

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
	public static string ValidateWithSamples(string value, string parameterName, params object?[] samples)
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

	/// <summary>
	/// Returns the text when every form of it is a composite format string that the call site can fill.
	/// </summary>
	/// <param name="value">The plural text to validate.</param>
	/// <param name="parameterName">The parameter or property name reported by the exception.</param>
	/// <param name="argumentCount">
	/// The number of arguments the call site formats a form with, the count included, which is <c>{0}</c>; a form may use
	/// fewer, and an index at or past this count is refused.
	/// </param>
	/// <returns><paramref name="value"/>, unchanged.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="value"/> or <paramref name="parameterName"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="argumentCount"/> is less than one.</exception>
	/// <exception cref="ArgumentException">
	/// A form is no composite format string, or it names an index that the call site does not supply; the message names
	/// the form.
	/// </exception>
	/// <remarks>
	/// Each form is checked as <see cref="Validate(string, string, int)"/> checks a single text.
	/// </remarks>
	public static PluralText ValidatePlural(PluralText value, string parameterName, int argumentCount)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(parameterName);

		ArgumentOutOfRangeException.ThrowIfLessThan(argumentCount, 1);

		foreach ((string form, string text) in value.GetForms())
		{
			try
			{
				_ = Validate(text, parameterName, argumentCount);
			}
			catch (ArgumentException exception)
			{
				throw new ArgumentException(
					$"The '{form}' form is no composite format string that its call site can fill with {argumentCount} argument(s).",
					parameterName,
					exception
				);
			}
		}

		return value;
	}

	/// <summary>Refuses a <see cref="char"/> as the count of arguments at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(PluralCountMessage, error: true)]
	public static PluralText ValidatePlural(PluralText value, string parameterName, char argumentCount)
		=> throw new NotSupportedException(PluralCountMessage);

	/// <summary>Refuses a <see cref="byte"/> as the count of arguments at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(PluralCountMessage, error: true)]
	public static PluralText ValidatePlural(PluralText value, string parameterName, byte argumentCount)
		=> throw new NotSupportedException(PluralCountMessage);

	/// <summary>Refuses a <see cref="sbyte"/> as the count of arguments at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(PluralCountMessage, error: true)]
	public static PluralText ValidatePlural(PluralText value, string parameterName, sbyte argumentCount)
		=> throw new NotSupportedException(PluralCountMessage);

	/// <summary>Refuses a <see cref="short"/> as the count of arguments at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(PluralCountMessage, error: true)]
	public static PluralText ValidatePlural(PluralText value, string parameterName, short argumentCount)
		=> throw new NotSupportedException(PluralCountMessage);

	/// <summary>Refuses a <see cref="ushort"/> as the count of arguments at compile time.</summary>
	/// <param name="value">Not used.</param>
	/// <param name="parameterName">Not used.</param>
	/// <param name="argumentCount">Not used.</param>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always, for a caller that calls it by reflection.</exception>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete(PluralCountMessage, error: true)]
	public static PluralText ValidatePlural(PluralText value, string parameterName, ushort argumentCount)
		=> throw new NotSupportedException(PluralCountMessage);
}

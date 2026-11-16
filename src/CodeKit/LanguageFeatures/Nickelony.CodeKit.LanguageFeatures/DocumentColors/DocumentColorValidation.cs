using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>Checks that a color holds the channels that the language server protocol allows.</summary>
internal static class DocumentColorValidation
{
	/// <summary>Returns the color when each of its channels is a number between 0 and 1.</summary>
	/// <param name="color">The color to check.</param>
	/// <param name="parameterName">The name of the parameter or property that holds the color.</param>
	/// <returns>The unchanged color.</returns>
	/// <exception cref="ArgumentOutOfRangeException">A channel is not a number between 0 and 1.</exception>
	internal static RgbColor Validate(RgbColor color, string parameterName)
	{
		if (!IsChannel(color.Red) || !IsChannel(color.Green) || !IsChannel(color.Blue) || !IsChannel(color.Alpha))
			throw new ArgumentOutOfRangeException(parameterName, color, "A color channel is a number between 0 and 1.");

		return color;
	}

	private static bool IsChannel(double channel) => channel >= 0.0 && channel <= 1.0;
}

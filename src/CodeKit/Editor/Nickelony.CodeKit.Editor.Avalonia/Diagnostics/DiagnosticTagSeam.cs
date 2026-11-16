using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

/// <summary>Gives the shared tag colorizer its Avalonia brush fade and strike decoration.</summary>
internal static class DiagnosticTagSeam
{
	/// <summary>
	/// Returns a brush whose opacity is scaled by <paramref name="opacity"/>; a brush that is not a solid color
	/// is returned as it is.
	/// </summary>
	internal static IBrush Fade(IBrush brush, double opacity) =>
		brush is ISolidColorBrush solid ? new ImmutableSolidColorBrush(solid.Color, solid.Opacity * opacity) : brush;

	/// <summary>
	/// Creates the decoration that strikes text through, in the color of the text when <paramref name="brush"/>
	/// is <see langword="null"/>.
	/// </summary>
	internal static TextDecorationCollection CreateStrike(IBrush? brush)
	{
		if (brush is null)
			return TextDecorations.Strikethrough;

		return [new TextDecoration { Location = TextDecorationLocation.Strikethrough, Stroke = brush }];
	}
}

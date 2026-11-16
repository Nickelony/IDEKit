using System.Windows;
using System.Windows.Media;

namespace Nickelony.CodeKit.Editor.Wpf.Diagnostics;

/// <summary>Gives the shared tag colorizer its WPF brush fade and strike decoration.</summary>
internal static class DiagnosticTagSeam
{
	/// <summary>Returns a frozen copy of a brush whose opacity is scaled by <paramref name="opacity"/>.</summary>
	internal static Brush Fade(Brush brush, double opacity)
	{
		Brush faded = brush.CloneCurrentValue();
		faded.Opacity = brush.Opacity * opacity;

		if (faded.CanFreeze)
			faded.Freeze();

		return faded;
	}

	/// <summary>
	/// Creates the decoration that strikes text through, in the color of the text when <paramref name="brush"/>
	/// is <see langword="null"/>.
	/// </summary>
	internal static TextDecorationCollection CreateStrike(Brush? brush)
	{
		if (brush is null)
			return TextDecorations.Strikethrough;

		Brush stroke = brush.IsFrozen ? brush : brush.CloneCurrentValue();

		var decoration = new TextDecoration(
			location: TextDecorationLocation.Strikethrough,
			pen: new Pen(stroke, 1.0),
			penOffset: 0.0,
			penOffsetUnit: TextDecorationUnit.FontRecommended,
			penThicknessUnit: TextDecorationUnit.FontRecommended
		);

		var decorations = new TextDecorationCollection { decoration };

		if (decorations.CanFreeze)
			decorations.Freeze();

		return decorations;
	}
}

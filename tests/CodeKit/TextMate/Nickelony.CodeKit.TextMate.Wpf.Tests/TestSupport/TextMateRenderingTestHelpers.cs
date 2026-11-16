using System.Windows.Media;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.TextMate.Wpf.Tests;

/// <summary>Provides the WPF half of the brush reader that the shared TextMate rendering tests call.</summary>
internal static class TextMateRenderingTestHelpers
{
	/// <summary>
	/// Tries to read the color of a brush that is a plain solid color; the binding's solid-brush type differs,
	/// so the runtime test is contained here.
	/// </summary>
	/// <param name="brush">The brush to read, or <see langword="null"/>.</param>
	/// <param name="color">The brush color when the brush is a solid color; otherwise, the default color.</param>
	/// <returns><see langword="true"/> when the brush is a solid-color brush.</returns>
	internal static bool TryGetBrushColor(Brush? brush, out Color color)
	{
		if (brush is SolidColorBrush solidBrush)
		{
			color = solidBrush.Color;
			return true;
		}

		color = default;
		return false;
	}
}

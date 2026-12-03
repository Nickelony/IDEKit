using Nickelony.CodeKit.Markdown.Planning;
#if AVALONIA
using Avalonia;

namespace Nickelony.CodeKit.Markdown.Avalonia;

#else
using System.Windows;

namespace Nickelony.CodeKit.Markdown.Wpf;

#endif // AVALONIA

/// <summary>Converts the render plan's neutral thickness to the toolkit's own thickness.</summary>
internal static class MarkdownThicknessConversion
{
	/// <summary>Returns the toolkit thickness whose four edges equal the neutral value.</summary>
	/// <param name="thickness">The neutral thickness.</param>
	/// <returns>The toolkit thickness.</returns>
	internal static Thickness ToEngine(MarkdownThickness thickness) =>
		new(left: thickness.Left, top: thickness.Top, right: thickness.Right, bottom: thickness.Bottom);
}

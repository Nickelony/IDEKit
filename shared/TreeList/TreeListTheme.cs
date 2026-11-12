#if AVALONIATREELIST
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIATREELIST

#if AVALONIATREELIST

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>The brushes of the drop indicator, of the text beside it and of the drag preview of a tree list view.</summary>
/// <remarks>
/// <see cref="Light"/> and <see cref="Dark"/> are complete themes. A host that follows its application theme
/// builds its own with a <c>with</c> expression, because a view keeps no reference to the resources of the toolkit. The rows, the boxes and the frame
/// of the view are not part of this record: they take their look from the keys of <see cref="TreeListResourceKeys"/>.
/// </remarks>
public sealed record TreeListTheme
{
	/// <summary>The light theme.</summary>
	public static TreeListTheme Light { get; } =
		new()
		{
			DropLine = Solid(alpha: 0xFF, red: 0x00, green: 0x78, blue: 0xD4),
			DropHighlightBackground = Solid(alpha: 0x33, red: 0x00, green: 0x78, blue: 0xD4),
			DropHighlightBorder = Solid(alpha: 0xFF, red: 0x00, green: 0x78, blue: 0xD4),
			PreviewBackground = Solid(alpha: 0xF0, red: 0x2D, green: 0x2D, blue: 0x30),
			PreviewForeground = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
		};

	/// <summary>The dark theme.</summary>
	public static TreeListTheme Dark { get; } =
		new()
		{
			DropLine = Solid(alpha: 0xFF, red: 0x00, green: 0x7F, blue: 0xD4),
			DropHighlightBackground = Solid(alpha: 0x40, red: 0x00, green: 0x7F, blue: 0xD4),
			DropHighlightBorder = Solid(alpha: 0xFF, red: 0x00, green: 0x7F, blue: 0xD4),
			PreviewBackground = Solid(alpha: 0xF0, red: 0x3C, green: 0x3C, blue: 0x3C),
			PreviewForeground = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
		};

	/// <summary>The line between two rows that shows where a drop lands.</summary>
	public required Brush DropLine { get; init; }

	/// <summary>The fill of the rows that a drop lands inside.</summary>
	public required Brush DropHighlightBackground { get; init; }

	/// <summary>The outline of the rows that a drop lands inside.</summary>
	public required Brush DropHighlightBorder { get; init; }

	/// <summary>The background of the drag preview and of the text beside the pointer.</summary>
	public required Brush PreviewBackground { get; init; }

	/// <summary>The text of the drag preview and of the text beside the pointer.</summary>
	public required Brush PreviewForeground { get; init; }

	private static SolidColorBrush Solid(byte alpha, byte red, byte green, byte blue)
	{
		SolidColorBrush brush = new(Color.FromArgb(a: alpha, r: red, g: green, b: blue));

#if !AVALONIATREELIST
		// The static themes are shared by every thread, and only a frozen brush can be.
		brush.Freeze();
#endif // AVALONIATREELIST

		return brush;
	}
}

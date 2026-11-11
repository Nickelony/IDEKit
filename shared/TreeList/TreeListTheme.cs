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

/// <summary>The brushes of a tree list view.</summary>
/// <remarks>
/// <see cref="Light"/> and <see cref="Dark"/> are complete themes. A host that follows its application theme builds
/// its own with a <c>with</c> expression, because a view keeps no reference to the resources of the toolkit.
/// </remarks>
public sealed record TreeListTheme
{
	/// <summary>The light theme.</summary>
	public static TreeListTheme Light { get; } =
		new()
		{
			Background = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
			Foreground = Solid(alpha: 0xFF, red: 0x1E, green: 0x1E, blue: 0x1E),
			SecondaryForeground = Solid(alpha: 0xFF, red: 0x76, green: 0x76, blue: 0x76),
			SelectionBackground = Solid(alpha: 0xFF, red: 0x00, green: 0x78, blue: 0xD4),
			SelectionForeground = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
			InactiveSelectionBackground = Solid(alpha: 0xFF, red: 0xE0, green: 0xE0, blue: 0xE0),
			FocusBorder = Solid(alpha: 0xFF, red: 0x00, green: 0x5A, blue: 0x9E),
			ErrorForeground = Solid(alpha: 0xFF, red: 0xC4, green: 0x2B, blue: 0x1C),
			WarningForeground = Solid(alpha: 0xFF, red: 0x9D, green: 0x5D, blue: 0x00),
			DropLine = Solid(alpha: 0xFF, red: 0x00, green: 0x78, blue: 0xD4),
			DropHighlightBackground = Solid(alpha: 0x33, red: 0x00, green: 0x78, blue: 0xD4),
			DropHighlightBorder = Solid(alpha: 0xFF, red: 0x00, green: 0x78, blue: 0xD4),
			EditBackground = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
			EditForeground = Solid(alpha: 0xFF, red: 0x1E, green: 0x1E, blue: 0x1E),
			PreviewBackground = Solid(alpha: 0xF0, red: 0x2D, green: 0x2D, blue: 0x30),
			PreviewForeground = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
		};

	/// <summary>The dark theme.</summary>
	public static TreeListTheme Dark { get; } =
		new()
		{
			Background = Solid(alpha: 0xFF, red: 0x25, green: 0x25, blue: 0x26),
			Foreground = Solid(alpha: 0xFF, red: 0xD4, green: 0xD4, blue: 0xD4),
			SecondaryForeground = Solid(alpha: 0xFF, red: 0x8C, green: 0x8C, blue: 0x8C),
			SelectionBackground = Solid(alpha: 0xFF, red: 0x09, green: 0x4F, blue: 0x8B),
			SelectionForeground = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
			InactiveSelectionBackground = Solid(alpha: 0xFF, red: 0x3A, green: 0x3D, blue: 0x41),
			FocusBorder = Solid(alpha: 0xFF, red: 0x00, green: 0x7F, blue: 0xD4),
			ErrorForeground = Solid(alpha: 0xFF, red: 0xF4, green: 0x87, blue: 0x71),
			WarningForeground = Solid(alpha: 0xFF, red: 0xCC, green: 0xA7, blue: 0x00),
			DropLine = Solid(alpha: 0xFF, red: 0x00, green: 0x7F, blue: 0xD4),
			DropHighlightBackground = Solid(alpha: 0x40, red: 0x00, green: 0x7F, blue: 0xD4),
			DropHighlightBorder = Solid(alpha: 0xFF, red: 0x00, green: 0x7F, blue: 0xD4),
			EditBackground = Solid(alpha: 0xFF, red: 0x3C, green: 0x3C, blue: 0x3C),
			EditForeground = Solid(alpha: 0xFF, red: 0xD4, green: 0xD4, blue: 0xD4),
			PreviewBackground = Solid(alpha: 0xF0, red: 0x3C, green: 0x3C, blue: 0x3C),
			PreviewForeground = Solid(alpha: 0xFF, red: 0xFF, green: 0xFF, blue: 0xFF),
		};

	/// <summary>The list background.</summary>
	public required Brush Background { get; init; }

	/// <summary>The text of a row.</summary>
	public required Brush Foreground { get; init; }

	/// <summary>The text of a loading row, a message and a read-only row.</summary>
	public required Brush SecondaryForeground { get; init; }

	/// <summary>The background of a selected row while the list has the keyboard focus.</summary>
	public required Brush SelectionBackground { get; init; }

	/// <summary>The text of a selected row while the list has the keyboard focus.</summary>
	public required Brush SelectionForeground { get; init; }

	/// <summary>The background of a selected row while the list has no keyboard focus.</summary>
	public required Brush InactiveSelectionBackground { get; init; }

	/// <summary>The outline of the focused row.</summary>
	public required Brush FocusBorder { get; init; }

	/// <summary>The text of an error issue of the rename box.</summary>
	public required Brush ErrorForeground { get; init; }

	/// <summary>The text of a warning issue of the rename box.</summary>
	public required Brush WarningForeground { get; init; }

	/// <summary>The line between two rows that shows where a drop lands.</summary>
	public required Brush DropLine { get; init; }

	/// <summary>The fill of the rows that a drop lands inside.</summary>
	public required Brush DropHighlightBackground { get; init; }

	/// <summary>The outline of the rows that a drop lands inside.</summary>
	public required Brush DropHighlightBorder { get; init; }

	/// <summary>The background of the rename box.</summary>
	public required Brush EditBackground { get; init; }

	/// <summary>The text of the rename box.</summary>
	public required Brush EditForeground { get; init; }

	/// <summary>The background of the drag preview.</summary>
	public required Brush PreviewBackground { get; init; }

	/// <summary>The text of the drag preview.</summary>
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

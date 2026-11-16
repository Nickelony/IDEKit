using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using IconImage = Avalonia.Media.IImage;
#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using IconImage = System.Windows.Media.ImageSource;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>
/// Gives each row of the completion popup a dot in the color of its kind.
/// </summary>
/// <remarks>The dots let a snippet, a keyword and a function that share a label tell apart at a glance.</remarks>
internal sealed class SampleCompletionIcons
{
	private static readonly ArgbColor s_callable = ArgbColor.FromRgb(0xB1, 0x80, 0xD7);
	private static readonly ArgbColor s_value = ArgbColor.FromRgb(0x4F, 0xA3, 0xE8);
	private static readonly ArgbColor s_type = ArgbColor.FromRgb(0xEE, 0x9D, 0x28);
	private static readonly ArgbColor s_keyword = ArgbColor.FromRgb(0x8A, 0x96, 0xA3);
	private static readonly ArgbColor s_snippet = ArgbColor.FromRgb(0x5C, 0xB8, 0x5C);
	private static readonly ArgbColor s_other = ArgbColor.FromRgb(0xA6, 0xA6, 0xA6);

	private readonly Dictionary<ArgbColor, IconImage> _dots = [];

	/// <summary>Returns the dot of the kind of an item, one image for each color.</summary>
	/// <param name="item">The item that a row shows.</param>
	internal IconImage For(CompletionItem item)
	{
		ArgbColor color = ColorOf(item.Kind);

		if (!_dots.TryGetValue(color, out IconImage? dot))
			_dots[color] = dot = CreateDot(color);

		return dot;
	}

	private static ArgbColor ColorOf(CompletionItemKind kind)
	{
		if (kind == CompletionItemKind.Method || kind == CompletionItemKind.Function || kind == CompletionItemKind.Constructor)
			return s_callable;

		if (kind == CompletionItemKind.Variable || kind == CompletionItemKind.Field || kind == CompletionItemKind.Property)
			return s_value;

		if (
			kind == CompletionItemKind.Class
			|| kind == CompletionItemKind.Struct
			|| kind == CompletionItemKind.Interface
			|| kind == CompletionItemKind.Enum
		)
		{
			return s_type;
		}

		if (kind == CompletionItemKind.Keyword)
			return s_keyword;

		return kind == CompletionItemKind.Snippet ? s_snippet : s_other;
	}

	private static DrawingImage CreateDot(ArgbColor color)
	{
#if AVALONIA
		return new DrawingImage(
			new GeometryDrawing { Brush = color.ToBrush(), Geometry = new EllipseGeometry(new Rect(x: 2.0, y: 2.0, width: 12.0, height: 12.0)) }
		);
#else
		var dot = new DrawingImage(new GeometryDrawing(color.ToBrush(), null, new EllipseGeometry(new Point(8.0, 8.0), 6.0, 6.0)));

		dot.Freeze();

		return dot;
#endif
	}
}

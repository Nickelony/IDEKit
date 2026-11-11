using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

#endif

/// <summary>The rows of the pinned header lines, which a text view shows over its first lines.</summary>
/// <remarks>
/// <para>
/// A row is as high as a text line and shows the text of its header line in the font of the editor, so the rows cover the first lines
/// of the view exactly. The strip is opaque, because the text it covers must not show through: <c>Background</c> is the editor background by default,
/// and a host that changes the editor background assigns it as well.
/// </para>
/// <para>
/// The strip must be created and used on the thread that owns the text view. Its rows do not take keyboard focus.
/// </para>
/// </remarks>
public sealed class StickyScrollStrip : Border
{
#if AVALONIAEDIT
	private static readonly Brush s_defaultBackground = Brushes.White;
#else
	private static readonly Brush s_defaultBackground = SystemColors.WindowBrush;
#endif

	private readonly StackPanel _rows = new();

	private IReadOnlyList<StickyScrollHeader> _headers = [];

	/// <summary>Creates a strip that shows nothing.</summary>
	public StickyScrollStrip()
	{
		Child = _rows;
		VerticalAlignment = VerticalAlignment.Top;

		SetShown(false);
	}

	/// <summary>Raised on the strip's thread after the user clicked a row.</summary>
	public event EventHandler<HeaderClickedEventArgs>? HeaderClicked;

	/// <summary>The height of a row; assign the line height of the text view.</summary>
	public double RowHeight { get; set; } = 18.0;

	/// <summary>The number of spaces a tab in a header line shows as.</summary>
	public int TabSize { get; set; } = 4;

	/// <summary>The background that the rows take when <c>Background</c> is not set; the factory assigns the editor's.</summary>
	internal Brush? EditorBackground { get; set; }

	/// <summary>The headers on show, from the outermost to the innermost.</summary>
	public IReadOnlyList<StickyScrollHeader> Headers => _headers;

	/// <summary>Replaces the rows on show.</summary>
	/// <param name="headers">The headers from the outermost to the innermost; an empty list hides the strip.</param>
	/// <exception cref="ArgumentNullException"><paramref name="headers"/> is <see langword="null"/>.</exception>
	public void ShowHeaders(IReadOnlyList<StickyScrollHeader> headers)
	{
		ArgumentNullException.ThrowIfNull(headers);

		_headers = headers;
		_rows.Children.Clear();

		foreach (StickyScrollHeader header in headers)
			_rows.Children.Add(CreateRow(header));

		SetShown(headers.Count > 0);
	}

	private void SetShown(bool isShown)
	{
#if AVALONIAEDIT
		IsVisible = isShown;
#else
		Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
#endif
	}

	private Button CreateRow(StickyScrollHeader header)
	{
		var text = new TextBlock
		{
			Text = header.Text.Replace("\t", new string(' ', Math.Max(1, TabSize)), StringComparison.Ordinal),
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center,
		};

		Button row = FlatButton.Create(text, Background ?? EditorBackground ?? s_defaultBackground);

		row.Height = RowHeight;
		row.Padding = new Thickness(0.0);
		row.HorizontalAlignment = HorizontalAlignment.Stretch;
		row.HorizontalContentAlignment = HorizontalAlignment.Left;
		row.VerticalContentAlignment = VerticalAlignment.Center;

		row.Click += (_, _) => HeaderClicked?.Invoke(this, new HeaderClickedEventArgs(header));

		return row;
	}
}

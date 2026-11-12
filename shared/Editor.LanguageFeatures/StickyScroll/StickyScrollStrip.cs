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
/// A row is as high as a text line and shows the text of its header line in the font of the editor, so the rows
/// cover the first lines of the view exactly, also when a line is not a whole number of pixels high. The strip is opaque, because the text
/// it covers must not show through: <c>Background</c> is the editor background by default. A value that a host assigns to <c>Background</c>
/// or <c>Foreground</c> stays, and the strip rebuilds its rows when any of the values it draws with changes, such as the row height
/// after a zoom or a color after a theme change. An editor with no background gives the rows the system window color on WPF and white on Avalonia,
/// which has no system window brush.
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

	private double _rowHeight = 18.0;
	private int _tabSize = 4;

	private Brush? _editorBackground;
	private Brush? _foreground;
	private Brush? _editorForeground;

	private FontFamily? _editorFontFamily;
	private double _editorFontSize = 12.0;

	/// <summary>Creates a strip that shows nothing.</summary>
	public StickyScrollStrip()
	{
		Child = _rows;
		VerticalAlignment = VerticalAlignment.Top;

#if AVALONIAEDIT
		// A text line is rarely a whole number of pixels high, and a layout pass that rounds each row up to the next pixel would make the strip cover
		// more than the lines its rows stand for, so the line below the last row, which a click on a header scrolls into place, would be cut.
		UseLayoutRounding = false;
#endif // AVALONIAEDIT

		SetShown(false);
	}

	/// <summary>Raised on the strip's thread after the user clicked a row.</summary>
	public event EventHandler<HeaderClickedEventArgs>? HeaderClicked;

	/// <summary>The height of a row; assign the line height of the text view.</summary>
	/// <remarks>
	/// A change rebuilds the rows on show.
	/// </remarks>
	public double RowHeight
	{
		get => _rowHeight;
		set => Assign(ref _rowHeight, value);
	}

	/// <summary>The number of spaces a tab in a header line shows as.</summary>
	/// <remarks>
	/// A change rebuilds the rows on show.
	/// </remarks>
	public int TabSize
	{
		get => _tabSize;
		set => Assign(ref _tabSize, value);
	}

	/// <summary>The background that the rows take when <c>Background</c> is not set; the factory assigns the editor's.</summary>
	internal Brush? EditorBackground
	{
		get => _editorBackground;
		set => Assign(ref _editorBackground, value);
	}

	/// <summary>
	/// The text color of the rows, or <see langword="null"/> for the color of the editor, which reads like the lines the rows cover.
	/// </summary>
	/// <remarks>
	/// A change rebuilds the rows on show.
	/// </remarks>
	public Brush? Foreground
	{
		get => _foreground;
		set => Assign(ref _foreground, value);
	}

	internal Brush? EditorForeground
	{
		get => _editorForeground;
		set => Assign(ref _editorForeground, value);
	}

	internal FontFamily? EditorFontFamily
	{
		get => _editorFontFamily;
		set => Assign(ref _editorFontFamily, value);
	}

	internal double EditorFontSize
	{
		get => _editorFontSize;
		set => Assign(ref _editorFontSize, value);
	}

	/// <summary>The headers on show, from the outermost to the innermost.</summary>
	public IReadOnlyList<StickyScrollHeader> Headers => _headers;

	/// <summary>Replaces the rows on show.</summary>
	/// <param name="headers">The headers from the outermost to the innermost; an empty list hides the strip.</param>
	/// <exception cref="ArgumentNullException"><paramref name="headers"/> is <see langword="null"/>.</exception>
	public void ShowHeaders(IReadOnlyList<StickyScrollHeader> headers)
	{
		ArgumentNullException.ThrowIfNull(headers);

		_headers = headers;

		BuildRows();
	}

#if AVALONIAEDIT
	/// <inheritdoc/>
	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);

		if (change.Property == BackgroundProperty)
			BuildRows();
	}
#else
	/// <inheritdoc/>
	protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
	{
		base.OnPropertyChanged(e);

		if (e.Property == BackgroundProperty)
			BuildRows();
	}
#endif // AVALONIAEDIT

	// A row copies the values it draws with, so a change of one of them rebuilds the rows that are on show.
	private void Assign<T>(ref T field, T value)
	{
		if (EqualityComparer<T>.Default.Equals(field, value))
			return;

		field = value;

		BuildRows();
	}

	private void BuildRows()
	{
		_rows.Children.Clear();

		foreach (StickyScrollHeader header in _headers)
			_rows.Children.Add(CreateRow(header));

		SetShown(_headers.Count > 0);
	}

	private void SetShown(bool isShown)
	{
#if AVALONIAEDIT
		IsVisible = isShown;
#else
		Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
#endif
	}

	// A row is a border around a text block, which needs no control template: a templated control inside the text view has no logical parent,
	// so the toolkit would not style it.
	private Border CreateRow(StickyScrollHeader header)
	{
		var row = new Border
		{
			Background = Background ?? EditorBackground ?? s_defaultBackground,
			Height = RowHeight,

			Child = new TextBlock
			{
				Foreground = Foreground ?? EditorForeground,
				FontSize = EditorFontSize,
				Text = header.Text.Replace("\t", new string(' ', Math.Max(1, TabSize)), StringComparison.Ordinal),
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center,
			},
		};

		if (EditorFontFamily is { } fontFamily)
			((TextBlock)row.Child).FontFamily = fontFamily;

#if AVALONIAEDIT
		// The press is handled so the text area does not start a selection under the row, and the release is the click.
		row.PointerPressed += (_, e) => e.Handled = true;

		row.PointerReleased += (_, e) =>
		{
			e.Handled = true;
			HeaderClicked?.Invoke(this, new HeaderClickedEventArgs(header));
		};
#else
		row.MouseLeftButtonDown += (_, e) => e.Handled = true;

		row.MouseLeftButtonUp += (_, e) =>
		{
			e.Handled = true;
			HeaderClicked?.Invoke(this, new HeaderClickedEventArgs(header));
		};
#endif // AVALONIAEDIT

		return row;
	}
}

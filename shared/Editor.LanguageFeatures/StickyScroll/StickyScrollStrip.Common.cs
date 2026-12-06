using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

#endif // AVALONIA

/// <summary>
/// The rows of the pinned header lines, which a text view shows over its first lines, a lookless control.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A row is as high as a text line and shows the text of its header line in the font of the editor, so the rows cover
/// the first lines of the view exactly, also when a line is not a whole number of pixels high.
/// </description>
/// </item>
/// <item><description>The strip is opaque, because the text it covers must not show through.</description></item>
/// <item>
/// <description>
/// Its <c>Background</c> and <c>Foreground</c> are the keys of <see cref="LanguageFeaturesResourceKeys"/>
/// that start with <c>StickyScrollStrip</c>, so a switch of the theme variant restyles the rows on show
/// with no rebuild, and a value that a host assigns to either property stays.
/// </description>
/// </item>
/// <item>
/// <description>A host whose editor draws with colors of its own sets the same colors on the strip.</description>
/// </item>
/// <item>
/// <description>
/// The default template names the part <c>PART_RowsHost</c>, a content presenter that shows the panel of the rows
/// over the background, and a template that lacks it shows no rows.
/// </description>
/// </item>
/// <item>
/// <description>
/// The strip creates its rows itself, so a test or a host reads them without a template. The rows are plain elements
/// and need no template of their own, because they are built again when the view scrolls.
/// </description>
/// </item>
/// <item>
/// <description>
/// The strip must be created and used on the thread that owns the text view. Its rows do not take keyboard focus.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class StickyScrollStrip
{
	internal const string RowsHostPartName = "PART_RowsHost";

	/// <summary>The name that assistive technology reads for a strip that the host did not name.</summary>
	internal const string AutomationName = "Sticky scroll";

	private readonly StackPanel _rows = new();

	private ContentPresenter? _rowsHost;
	private double _rowHeight = 18.0;
	private int _tabSize = 4;

	private FontFamily? _editorFontFamily;
	private double _editorFontSize = 12.0;

	/// <summary>Raised on the strip's thread after the user activated a row.</summary>
	public event EventHandler<HeaderActivatedEventArgs>? HeaderActivated;

	/// <summary>
	/// The height of a row. <see cref="StickyScrollControllerFactory"/> keeps it at the line height of the text view
	/// and overwrites a host value on the next scroll; a host assigns it only for a strip it shows without the factory.
	/// </summary>
	/// <remarks>
	/// A change rebuilds the rows on show.
	/// </remarks>
	public double RowHeight
	{
		get => _rowHeight;
		set => Assign(ref _rowHeight, value);
	}

	/// <summary>
	/// The number of spaces a tab in a header line shows as. <see cref="StickyScrollControllerFactory"/> keeps it at the
	/// indentation size of the text area and overwrites a host value on the next scroll; a host assigns it only for a
	/// strip it shows without the factory.
	/// </summary>
	/// <remarks>
	/// A change rebuilds the rows on show.
	/// </remarks>
	public int TabSize
	{
		get => _tabSize;
		set => Assign(ref _tabSize, value);
	}

	/// <summary>The headers on show, from the outermost to the innermost.</summary>
	public IReadOnlyList<StickyScrollHeader> Headers { get; private set; } = [];

	/// <summary>
	/// The number of times the template was applied, which stays at one while the control shows its content
	/// again and again.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>The panel that holds the rows, which the template shows in its host part.</summary>
	internal Panel Rows => _rows;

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

	/// <summary>Replaces the rows on show.</summary>
	/// <param name="headers">The headers from the outermost to the innermost; an empty list hides the strip.</param>
	/// <exception cref="ArgumentNullException"><paramref name="headers"/> is <see langword="null"/>.</exception>
	public void SetHeaders(IReadOnlyList<StickyScrollHeader> headers)
	{
		ArgumentNullException.ThrowIfNull(headers);

		Headers = headers;

		BuildRows();
	}

	private void CountTemplate() => TemplateApplyCount++;

	// The part shows the panel of the rows, and a template that lacks the part shows none. The panel has one parent, so the host of an earlier
	// template lets it go before the new host takes it.
	private void AttachParts(ContentPresenter? rowsHost)
	{
		if (_rowsHost is not null)
			_rowsHost.Content = null;

		_rowsHost = rowsHost;

		if (rowsHost is not null)
			rowsHost.Content = _rows;
	}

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

		foreach (StickyScrollHeader header in Headers)
			_rows.Children.Add(CreateRow(header));

		SetShown(Headers.Count > 0);
	}

	private void SetShown(bool isShown)
	{
#if AVALONIA
		IsVisible = isShown;
#else
		Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
#endif
	}

	// A row is a border around a text block, which needs no control template: the strip draws the opaque background behind its rows, and the text takes
	// the foreground of the strip. The border is transparent rather than empty, so a click lands on the row.
	private Border CreateRow(StickyScrollHeader header)
	{
		var row = new Border
		{
			Background = Brushes.Transparent,
			Height = RowHeight,

			Child = new TextBlock
			{
				FontSize = EditorFontSize,
				Text = header.Text.Replace("\t", new string(' ', Math.Max(1, TabSize)), StringComparison.Ordinal),
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center,
			},
		};

		if (EditorFontFamily is { } fontFamily)
			((TextBlock)row.Child).FontFamily = fontFamily;

#if AVALONIA
		// The press is handled so the text area does not start a selection under the row, and the release is the click. Only the left button
		// takes part, as in WPF, so a right or middle press reaches the text area and its context menu.
		row.PointerPressed += (_, e) =>
		{
			if (e.GetCurrentPoint(row).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
				e.Handled = true;
		};

		row.PointerReleased += (_, e) =>
		{
			if (e.InitialPressMouseButton != MouseButton.Left)
				return;

			e.Handled = true;
			HeaderActivated?.Invoke(this, new HeaderActivatedEventArgs(header));
		};
#else
		row.MouseLeftButtonDown += (_, e) => e.Handled = true;

		row.MouseLeftButtonUp += (_, e) =>
		{
			e.Handled = true;
			HeaderActivated?.Invoke(this, new HeaderActivatedEventArgs(header));
		};
#endif // AVALONIA

		return row;
	}
}

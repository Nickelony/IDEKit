using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Element = Avalonia.Controls.Control;
using FontWeights = Avalonia.Media.FontWeight;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Element = System.Windows.UIElement;
using FontWeights = System.Windows.FontWeights;
using ShapePath = System.Windows.Shapes.Path;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

#endif // AVALONIA

/// <summary>
/// A bar of the segments of a symbol path, each of which opens the list of its sibling symbols, a lookless control.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The bar draws the path that <see cref="SetSegments"/> hands it, and raises <see cref="SymbolActivated"/> for a
/// symbol the user picks from a list. A <c>BreadcrumbsController</c> connects it to the caret of an editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see cref="FileName"/> shows the name of the document before the path, so an empty path still shows
/// where the caret is, and a <see cref="FileIcon"/> shows an icon before that name.
/// </description>
/// </item>
/// <item>
/// <description>
/// The bar has the height of the key <see cref="LanguageFeaturesResourceKeys.BreadcrumbBarHeight"/> whatever its font, its
/// icons or its path are, and its empty path, so the text view under it does not move when the caret leaves a
/// symbol or the glyphs of a font are taller. A segment is as high as the bar allows it, and its content is centered.
/// Only the host hides the bar.
/// </description>
/// </item>
/// <item>
/// <description>
/// A separator is a chevron, a stroke of the geometry of the key
/// <see cref="LanguageFeaturesResourceKeys.BreadcrumbBarSeparatorGeometry"/> in the foreground of the bar, so it reads as an
/// arrow at every size of the font.
/// </description>
/// </item>
/// <item>
/// <description>
/// The look is a key of <see cref="LanguageFeaturesResourceKeys"/>
/// or a standard property of the control. The segments take its foreground, font and font size.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template names the part <c>PART_SegmentsHost</c>, a content presenter that shows the panel
/// of the segments. A template that lacks the part shows no segments.
/// </description>
/// </item>
/// <item>
/// <description>
/// The bar creates its segments itself, so a test or a host reads and configures them without a template.
/// </description>
/// </item>
/// <item>
/// <description>
/// With an <see cref="IconFactory"/>, each segment and each entry of a list shows the icon of its symbol
/// before its name, and the function runs for each segment on every path that is shown and for each entry on every
/// opening of a list.
/// </description>
/// </item>
/// <item><description>The bar must be created and used on the thread that owns it.</description></item>
/// <item>
/// <description>
/// The segments do not take keyboard focus, but the list of a segment, a context menu, does while it is open.
/// A host that wants the editor focused after an activation moves the focus when it handles
/// <see cref="SymbolActivated"/>, as <see cref="BreadcrumbsControllerFactory"/> does.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class BreadcrumbBar
{
	internal const string SegmentsHostPartName = "PART_SegmentsHost";

	/// <summary>The name that assistive technology reads for a bar that the host did not name.</summary>
	internal const string AutomationName = "Breadcrumbs";

	// The width and the height of an image that the icon factory returns.
	private const double IconSize = 16.0;

	// The box of the chevron between two segments, which the geometry of its key is drawn in, and the width of its stroke.
	private const double SeparatorWidth = 8.0;
	private const double SeparatorHeight = 16.0;
	private const double SeparatorStrokeThickness = 1.2;

	private readonly StackPanel _segmentsPanel = new() { Orientation = Orientation.Horizontal };

	private ContentPresenter? _segmentsHost;

	private Func<DocumentSymbol, object?>? _iconFactory;

	private object? _fileIcon;

	// The panel that holds the icon and the label of the file segment while there is an icon, so a rebuild can release an icon element.
	private StackPanel? _fileSegment;

	private string _fileName = string.Empty;

	/// <summary>Creates a bar that shows an empty row.</summary>
	public BreadcrumbBar() => BuildSegments();

	/// <summary>Raised on the bar's thread after the user activated a symbol from the list of a segment.</summary>
	public event EventHandler<SymbolActivatedEventArgs>? SymbolActivated;

	/// <summary>
	/// The function that creates the icon of a symbol, which a segment and an entry of a list show before the name;
	/// defaults to <see langword="null"/>, which shows names only.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The function returns an element, or an image (an <c>ImageSource</c> in WPF and an <c>IImage</c> in Avalonia)
	/// that the bar draws at 16 by 16, or <see langword="null"/> for a symbol that has no icon. It runs on the thread
	/// of the bar, so it returns a new element for each call; an image may be shared.
	/// </para>
	/// <para>
	/// The bar calls the function once for each segment on every build of the segments, which every
	/// <see cref="SetSegments"/> does, and once for each sibling of the segment on every opening of its list, which
	/// builds an entry for each sibling without virtualization. A file of 500 top-level functions therefore asks for
	/// 500 icons at each opening, so a host caches one image for each kind and returns it for every call.
	/// </para>
	/// <para>
	/// An exception that the function throws is not caught: it leaves <see cref="SetSegments"/> or the opening of the
	/// list to its caller, as the icon factory of the tree list does, so the function returns <see langword="null"/>
	/// for a symbol that it cannot draw.
	/// </para>
	/// <para>
	/// A change builds the segments on show again.
	/// </para>
	/// </remarks>
	public Func<DocumentSymbol, object?>? IconFactory
	{
		get => _iconFactory;
		set
		{
			_iconFactory = value;

			BuildSegments();
		}
	}

	/// <summary>
	/// The name of the document, which the bar shows as a segment that picks nothing before the segments of the path.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// An empty name shows no such segment. A change builds the segments on show again.
	/// </remarks>
	public string FileName
	{
		get => _fileName;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			if (string.Equals(_fileName, value, StringComparison.Ordinal))
				return;

			_fileName = value;

			BuildSegments();
		}
	}

	/// <summary>
	/// The icon that the bar shows before the <see cref="FileName"/> label; defaults to <see langword="null"/>, which
	/// shows no icon.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The value is an element, or an image (an <c>ImageSource</c> in WPF and an <c>IImage</c> in Avalonia) that the bar
	/// draws at 16 by 16. Any other value shows no icon. The bar shows an icon only with a file name, because the icon
	/// belongs to the file segment.
	/// </para>
	/// <para>
	/// An element has one parent, so a host that wants another icon assigns another element, and an image may be shared.
	/// A change builds the segments on show again.
	/// </para>
	/// </remarks>
	public object? FileIcon
	{
		get => _fileIcon;
		set
		{
			if (ReferenceEquals(_fileIcon, value))
				return;

			_fileIcon = value;

			BuildSegments();
		}
	}

	/// <summary>The segments on show, from the outermost to the innermost.</summary>
	public IReadOnlyList<DocumentSymbolPathSegment> Segments { get; private set; } = [];

	/// <summary>
	/// The number of times the template was applied, which stays at one while the control shows its content
	/// again and again.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>
	/// The panel that holds the segments and the separators, which the template shows in its host part.
	/// </summary>
	internal Panel SegmentsPanel => _segmentsPanel;

	/// <summary>Replaces the segments on show.</summary>
	/// <param name="segments">
	/// The segments from the outermost to the innermost; an empty list shows an empty row as high as a row of segments.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="segments"/> is <see langword="null"/>.</exception>
	public void SetSegments(IReadOnlyList<DocumentSymbolPathSegment> segments)
	{
		ArgumentNullException.ThrowIfNull(segments);

		Segments = segments;

		BuildSegments();
	}

	private void CountTemplate() => TemplateApplyCount++;

	// The part shows the panel of the segments, and a template that lacks the part shows none. The panel has one parent, so the host of an earlier
	// template lets it go before the new host takes it.
	private void AttachParts(ContentPresenter? segmentsHost)
	{
		if (_segmentsHost is not null)
			_segmentsHost.Content = null;

		_segmentsHost = segmentsHost;

		if (segmentsHost is not null)
			segmentsHost.Content = _segmentsPanel;
	}

	private void BuildSegments()
	{
		_segmentsPanel.Children.Clear();
		_fileSegment?.Children.Clear();

		_fileSegment = null;

		bool hasFileName = _fileName.Length > 0;

		// A caret outside every symbol has no path, and a bar that shrank to its padding would move the text view under it, so a bar with nothing
		// to show keeps one invisible segment that gives the row the height of a row of segments.
		if (hasFileName)
			_segmentsPanel.Children.Add(CreateFileSegment());
		else if (Segments.Count == 0)
			_segmentsPanel.Children.Add(CreateGap());

		for (int i = 0; i < Segments.Count; i++)
		{
			if (i > 0 || hasFileName)
				_segmentsPanel.Children.Add(CreateSeparator());

			_segmentsPanel.Children.Add(CreateSegment(Segments[i]));
		}
	}

	private Button CreateSegment(DocumentSymbolPathSegment segment)
	{
		Button button = CreateButton(CreateSegmentContent(segment.Symbol));

		// A segment with an icon has a panel for its content, which gives a button no name, so the name comes from the symbol.
		AutomationProperties.SetName(button, segment.Symbol.Name);

		button.Click += (_, _) => OpenList(button, segment);

		return button;
	}

	// The file segment is the label alone, or the icon and the label side by side. The label's padding keeps them apart, and the margin
	// puts the icon where the icon of a symbol segment starts, after the padding of the button.
	private Element CreateFileSegment()
	{
		TextBlock label = CreateLabel(_fileName);

		if (ToIconElement(_fileIcon) is not { } icon)
			return label;

		_fileSegment = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(left: 4, top: 0, right: 0, bottom: 0) };

		_fileSegment.Children.Add(icon);
		_fileSegment.Children.Add(label);

		return _fileSegment;
	}

	// A label has the height of a segment with a one-line name, because it takes the padding of a segment, and it picks nothing.
	private TextBlock CreateLabel(string text)
	{
		var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };

		ApplyLabelLook(label);

		return label;
	}

	// The gap is a label of a no-break space that the pointer and assistive technology skip.
	private TextBlock CreateGap()
	{
		TextBlock gap = CreateLabel("\u00A0");

		HideGap(gap);

		return gap;
	}

	// A segment of a symbol with no icon keeps the plain name. With one, the content is the icon and the name side by side, and the name takes
	// the foreground of the segment, because a text block that inherits its foreground takes the one that an implicit TextBlock style of the host sets.
	private object CreateSegmentContent(DocumentSymbol symbol)
	{
		if (CreateIcon(symbol) is not { } icon)
			return symbol.Name;

		var name = new TextBlock { Text = symbol.Name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left: 4, top: 0, right: 0, bottom: 0) };

#if AVALONIA
		name.Bind(
			TextBlock.ForegroundProperty,

			new Binding(nameof(Button.Foreground))
			{
				RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(Button) },
			}
		);
#else
		name.SetBinding(
			TextBlock.ForegroundProperty,
			new Binding(nameof(Button.Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) }
		);
#endif // AVALONIA

		var panel = new StackPanel { Orientation = Orientation.Horizontal };

		panel.Children.Add(icon);
		panel.Children.Add(name);

		return panel;
	}

	private Element? CreateIcon(DocumentSymbol symbol) => ToIconElement(_iconFactory?.Invoke(symbol));

	// The element of an icon, or null when the value is none. An image is drawn at the size of an icon of a menu.
	private static Element? ToIconElement(object? icon)
	{
		return icon switch
		{
			Element element => element,
#if AVALONIA
			IImage image => new Image { Source = image, Width = IconSize, Height = IconSize, VerticalAlignment = VerticalAlignment.Center },
#else
			ImageSource image => new Image { Source = image, Width = IconSize, Height = IconSize, VerticalAlignment = VerticalAlignment.Center },
#endif // AVALONIA
			_ => null,
		};
	}

	private Button CreateButton(object content)
	{
		var button = new Button { Content = content, Focusable = false };

		ApplySegmentStyle(button);

		return button;
	}

	private ShapePath CreateSeparator()
	{
		var separator = new ShapePath
		{
			Width = SeparatorWidth,
			Height = SeparatorHeight,
			StrokeThickness = SeparatorStrokeThickness,
			VerticalAlignment = VerticalAlignment.Center,
			IsHitTestVisible = false,
		};

		ApplySeparatorLook(separator);

		return separator;
	}

	private void OpenList(Button anchor, DocumentSymbolPathSegment segment)
	{
		ContextMenu menu = CreateMenu(segment);

#if AVALONIA
		menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
		menu.Open(anchor);
#else
		menu.PlacementTarget = anchor;
		menu.Placement = PlacementMode.Bottom;
		menu.IsOpen = true;
#endif
	}

	/// <summary>
	/// Creates the list of the siblings of a segment, with an item for each sibling
	/// that raises <see cref="SymbolActivated"/>.
	/// </summary>
	/// <param name="segment">The segment whose siblings the list shows.</param>
	/// <returns>The list, which is not open yet.</returns>
	internal ContextMenu CreateMenu(DocumentSymbolPathSegment segment)
	{
		var menu = new ContextMenu { MaxHeight = 400.0 };

		ApplyMenuStyle(menu);

		foreach (DocumentSymbol sibling in segment.Siblings)
		{
			// The header is a text element, so a name with an underscore is not read as an access key, and the item is named for assistive technology.
			var item = new MenuItem { Header = new TextBlock { Text = sibling.Name } };

			AutomationProperties.SetName(item, sibling.Name);

			if (CreateIcon(sibling) is { } icon)
				item.Icon = icon;

			// The symbol of the segment stands out, so the list shows where the caret is among its siblings.
			if (ReferenceEquals(sibling, segment.Symbol))
				item.FontWeight = FontWeights.Bold;

			item.Click += (_, _) => SymbolActivated?.Invoke(this, new SymbolActivatedEventArgs(sibling));
			menu.Items.Add(item);
		}

		return menu;
	}
}

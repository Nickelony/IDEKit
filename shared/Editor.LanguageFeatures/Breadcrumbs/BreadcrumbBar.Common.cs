using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
#if AVALONIA
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using FontWeights = Avalonia.Media.FontWeight;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FontWeights = System.Windows.FontWeights;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

#endif // AVALONIA

/// <summary>
/// A bar of the segments of a symbol path, each of which opens the list of its sibling symbols, a lookless control.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The bar draws the path that <see cref="ShowPath"/> hands it, and raises <see cref="SymbolPicked"/> for a symbol
/// the user picks from a list. A <c>BreadcrumbsController</c> connects it to the caret of an editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see cref="FileName"/> shows the name of the document before the path, so an empty path still shows
/// where the caret is.
/// </description>
/// </item>
/// <item>
/// <description>
/// The bar keeps its height while its path is empty, so the text view under it does not move when the caret
/// leaves a symbol. Only the host hides it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The look is a key of <see cref="LanguageFeaturesResourceKeys"/>
/// or a standard property of the control. The segments take its foreground, font and font size, and the bar builds
/// them again when the <see cref="Separator"/> changes.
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
/// <item><description>The bar must be created and used on the thread that owns it.</description></item>
/// <item>
/// <description>
/// The segments do not take keyboard focus, but the list of a segment, a context menu, does while it is open.
/// A host that wants the editor focused after a pick moves the focus when it handles <see cref="SymbolPicked"/>,
/// as <see cref="BreadcrumbsControllerFactory"/> does.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class BreadcrumbBar
{
	internal const string SegmentsHostPartName = "PART_SegmentsHost";

	/// <summary>The name that assistive technology reads for a bar that the host did not name.</summary>
	internal const string AutomationName = "Breadcrumbs";

	private readonly StackPanel _segments = new() { Orientation = Orientation.Horizontal };

	private ContentPresenter? _segmentsHost;

	private string _separator = "›";
	private string _fileName = string.Empty;

	/// <summary>Creates a bar that shows an empty row.</summary>
	public BreadcrumbBar() => BuildSegments();

	/// <summary>Raised on the bar's thread after the user picked a symbol from the list of a segment.</summary>
	public event EventHandler<SymbolPickedEventArgs>? SymbolPicked;

	/// <summary>The text between two segments; defaults to a right-pointing angle quote.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A change builds the segments on show again.
	/// </remarks>
	public string Separator
	{
		get => _separator;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			if (string.Equals(_separator, value, StringComparison.Ordinal))
				return;

			_separator = value;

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

	/// <summary>The segments on show, from the outermost to the innermost.</summary>
	public IReadOnlyList<DocumentSymbolPathSegment> Path { get; private set; } = [];

	/// <summary>
	/// The number of times the template was applied, which stays at one while the control shows its content
	/// again and again.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>
	/// The panel that holds the segments and the separators, which the template shows in its host part.
	/// </summary>
	internal Panel Segments => _segments;

	/// <summary>Replaces the segments on show.</summary>
	/// <param name="path">
	/// The segments from the outermost to the innermost; an empty list shows an empty row as high as a row of segments.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public void ShowPath(IReadOnlyList<DocumentSymbolPathSegment> path)
	{
		ArgumentNullException.ThrowIfNull(path);

		Path = path;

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
			segmentsHost.Content = _segments;
	}

	private void BuildSegments()
	{
		_segments.Children.Clear();

		bool hasFileName = _fileName.Length > 0;

		// A caret outside every symbol has no path, and a bar that shrank to its padding would move the text view under it, so a bar with nothing
		// to show keeps one invisible segment that gives the row the height of a row of segments.
		if (hasFileName)
			_segments.Children.Add(CreateLabel(_fileName));
		else if (Path.Count == 0)
			_segments.Children.Add(CreateGap());

		for (int i = 0; i < Path.Count; i++)
		{
			if (i > 0 || hasFileName)
				_segments.Children.Add(CreateSeparator());

			_segments.Children.Add(CreateSegment(Path[i]));
		}
	}

	private Button CreateSegment(DocumentSymbolPathSegment segment)
	{
		Button button = CreateButton(segment.Symbol.Name);

		button.Click += (_, _) => OpenList(button, segment);

		return button;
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

	private Button CreateButton(string text)
	{
		var button = new Button { Content = text, Focusable = false };

		ApplySegmentStyle(button);

		return button;
	}

	private TextBlock CreateSeparator()
	{
		var separator = new TextBlock { Text = _separator, VerticalAlignment = VerticalAlignment.Center };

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
	/// that raises <see cref="SymbolPicked"/>.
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

			// The symbol of the segment stands out, so the list shows where the caret is among its siblings.
			if (ReferenceEquals(sibling, segment.Symbol))
				item.FontWeight = FontWeights.Bold;

			item.Click += (_, _) => SymbolPicked?.Invoke(this, new SymbolPickedEventArgs(sibling));
			menu.Items.Add(item);
		}

		return menu;
	}
}

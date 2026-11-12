using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using FontWeights = Avalonia.Media.FontWeight;
using PropertyChangedArgs = Avalonia.AvaloniaPropertyChangedEventArgs;
using Thickness = Avalonia.Thickness;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FontWeights = System.Windows.FontWeights;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

#endif

/// <summary>A bar of the segments of a symbol path, each of which opens the list of its sibling symbols.</summary>
/// <remarks>
/// <para>
/// The bar draws what <see cref="ShowPath"/> hands it and raises <see cref="SymbolPicked"/> for a symbol the user picks
/// from a list; a <c>BreadcrumbsController</c> connects it to the caret of an editor. The segments copy the bar's foreground, font and font size
/// and the <see cref="Separator"/>, and the bar builds them again when one of those changes.
/// </para>
/// <para>
/// The bar must be created and used on the thread that owns it. Its segments do not take keyboard focus, but the list of a segment is a context menu,
/// which does while it is open, so a host that wants the editor focused after a pick moves the focus when it handles <see cref="SymbolPicked"/>,
/// as the factory of the controller does.
/// </para>
/// </remarks>
public sealed class BreadcrumbBar : UserControl
{
	private readonly StackPanel _segments = new() { Orientation = Orientation.Horizontal };

	private IReadOnlyList<DocumentSymbolPathSegment> _path = [];
	private string _separator = "›";

	/// <summary>Creates an empty bar.</summary>
	public BreadcrumbBar()
	{
		Content = _segments;
		Padding = new Thickness(left: 8.0, top: 2.0, right: 8.0, bottom: 2.0);
	}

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

	/// <summary>The segments on show, from the outermost to the innermost.</summary>
	public IReadOnlyList<DocumentSymbolPathSegment> Path => _path;

	/// <summary>Replaces the segments on show.</summary>
	/// <param name="path">The segments from the outermost to the innermost; an empty list shows an empty bar.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public void ShowPath(IReadOnlyList<DocumentSymbolPathSegment> path)
	{
		ArgumentNullException.ThrowIfNull(path);

		_path = path;

		BuildSegments();
	}

#if AVALONIAEDIT
	/// <inheritdoc/>
	protected override void OnPropertyChanged(PropertyChangedArgs change)
	{
		base.OnPropertyChanged(change);

		if (change.Property == ForegroundProperty || change.Property == FontFamilyProperty || change.Property == FontSizeProperty)
			BuildSegments();
	}
#else
	/// <inheritdoc/>
	protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
	{
		base.OnPropertyChanged(e);

		if (e.Property == ForegroundProperty || e.Property == FontFamilyProperty || e.Property == FontSizeProperty)
			BuildSegments();
	}
#endif // AVALONIAEDIT

	private void BuildSegments()
	{
		_segments.Children.Clear();

		for (int i = 0; i < _path.Count; i++)
		{
			if (i > 0)
				_segments.Children.Add(CreateSeparator());

			_segments.Children.Add(CreateSegment(_path[i]));
		}
	}

	private Button CreateSegment(DocumentSymbolPathSegment segment)
	{
		Button button = FlatButton.Create(segment.Symbol.Name, Brushes.Transparent);

		button.Foreground = Foreground;
		button.FontFamily = FontFamily;
		button.FontSize = FontSize;
		button.Padding = new Thickness(left: 4.0, top: 1.0, right: 4.0, bottom: 1.0);

		button.Click += (_, _) => OpenList(button, segment);

		return button;
	}

	private TextBlock CreateSeparator()
	{
		return new()
		{
			Text = _separator,
			Foreground = Foreground,
			FontFamily = FontFamily,
			FontSize = FontSize,
			Opacity = 0.6,
			VerticalAlignment = VerticalAlignment.Center,
		};
	}

	private void OpenList(Button anchor, DocumentSymbolPathSegment segment)
	{
		var menu = new ContextMenu { MaxHeight = 400.0 };

		foreach (DocumentSymbol sibling in segment.Siblings)
		{
			var item = new MenuItem { Header = sibling.Name };

			// The symbol of the segment stands out, so the list shows where the caret is among its siblings.
			if (ReferenceEquals(sibling, segment.Symbol))
				item.FontWeight = FontWeights.Bold;

			item.Click += (_, _) => SymbolPicked?.Invoke(this, new SymbolPickedEventArgs(sibling));
			menu.Items.Add(item);
		}

#if AVALONIAEDIT
		menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
		menu.Open(anchor);
#else
		menu.PlacementTarget = anchor;
		menu.Placement = PlacementMode.Bottom;
		menu.IsOpen = true;
#endif
	}
}

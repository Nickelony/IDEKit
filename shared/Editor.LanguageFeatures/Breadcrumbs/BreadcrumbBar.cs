using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using FontWeights = Avalonia.Media.FontWeight;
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
/// The bar draws what <see cref="ShowPath"/> hands it and raises <see cref="SymbolPicked"/> for a symbol the user picks from a list;
/// a <c>BreadcrumbsController</c> connects it to the caret of an editor. The segments take the bar's foreground, font and font size at the time
/// <see cref="ShowPath"/> builds them, so a host that changes the look calls <see cref="ShowPath"/> with <see cref="Path"/> again.
/// </para>
/// <para>
/// The bar must be created and used on the thread that owns it. Its segments do not take keyboard focus, so picking a symbol never moves the focus
/// out of the editor.
/// </para>
/// </remarks>
public sealed class BreadcrumbBar : UserControl
{
	private readonly StackPanel _segments = new() { Orientation = Orientation.Horizontal };

	private IReadOnlyList<DocumentSymbolPathSegment> _path = [];

	/// <summary>Creates an empty bar.</summary>
	public BreadcrumbBar()
	{
		Content = _segments;
		Padding = new Thickness(left: 8.0, top: 2.0, right: 8.0, bottom: 2.0);
	}

	/// <summary>Raised on the bar's thread after the user picked a symbol from the list of a segment.</summary>
	public event EventHandler<SymbolPickedEventArgs>? SymbolPicked;

	/// <summary>The text between two segments; defaults to a right-pointing angle quote.</summary>
	public string Separator { get; set; } = "›";

	/// <summary>The segments on show, from the outermost to the innermost.</summary>
	public IReadOnlyList<DocumentSymbolPathSegment> Path => _path;

	/// <summary>Replaces the segments on show.</summary>
	/// <param name="path">The segments from the outermost to the innermost; an empty list shows an empty bar.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public void ShowPath(IReadOnlyList<DocumentSymbolPathSegment> path)
	{
		ArgumentNullException.ThrowIfNull(path);

		_path = path;
		_segments.Children.Clear();

		for (int i = 0; i < path.Count; i++)
		{
			if (i > 0)
				_segments.Children.Add(CreateSeparator());

			_segments.Children.Add(CreateSegment(path[i]));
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
			Text = Separator,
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

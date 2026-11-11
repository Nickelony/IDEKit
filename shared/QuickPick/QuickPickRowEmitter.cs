using Nickelony.Toolkit.FuzzyMatching;
#if AVALONIAQUICKPICK
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using IconImage = Avalonia.Media.IImage;
using RowElement = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Controls;
using IconImage = System.Windows.Media.ImageSource;
using RowElement = System.Windows.UIElement;
#endif // AVALONIAQUICKPICK

#if AVALONIAQUICKPICK

namespace Nickelony.Toolkit.QuickPick.Avalonia;

#else

namespace Nickelony.Toolkit.QuickPick.Wpf;

#endif

/// <summary>
/// Writes the default visual tree of one quick-pick row: a separator, or an item with its icon, label, description, detail and trailing text.
/// </summary>
/// <remarks>
/// The label and the description draw the characters of their highlight ranges bold. The label of a deprecated
/// item is struck through. The description, the detail, the trailing text and a separator are drawn at reduced opacity, and a disabled item is dimmed
/// as a whole, so the colors of the row follow its foreground.
/// </remarks>
internal static class QuickPickRowEmitter
{
	private const double IconSize = 16.0;
	private const double DimmedOpacity = 0.65;
	private const double DisabledOpacity = 0.45;

	/// <summary>Writes the visual tree of a row.</summary>
	/// <param name="row">The row to draw.</param>
	/// <param name="theme">The theme, which sets the least height of a row.</param>
	/// <param name="resolveIcon">The hook that maps an icon key to an image, or <see langword="null"/> when the host draws no icons.</param>
	internal static RowElement Emit(QuickPickRow row, QuickPickTheme theme, Func<string, IconImage?>? resolveIcon)
	{
		if (row.Item is { } item)
			return EmitItem(item, theme, resolveIcon);

		return row.Message is { } message ? EmitMessage(message, theme) : EmitSeparator(row.SeparatorLabel ?? string.Empty, theme);
	}

	private static TextBlock EmitMessage(string text, QuickPickTheme theme)
	{
		return new TextBlock
		{
			Text = text,
			Opacity = DimmedOpacity,
			Margin = new Thickness(left: 8.0, top: 6.0, right: 8.0, bottom: 6.0),
			MinHeight = theme.RowHeight * 0.6,
		};
	}

	private static TextBlock EmitSeparator(string label, QuickPickTheme theme)
	{
		return new TextBlock
		{
			Text = label,
			Opacity = DimmedOpacity,
			Margin = new Thickness(left: 8.0, top: 6.0, right: 8.0, bottom: 2.0),
			MinHeight = theme.RowHeight * 0.6,
		};
	}

	private static DockPanel EmitItem(QuickPickItem item, QuickPickTheme theme, Func<string, IconImage?>? resolveIcon)
	{
		var panel = new DockPanel { MinHeight = theme.RowHeight, Margin = new Thickness(left: 6.0, top: 2.0, right: 6.0, bottom: 2.0) };

		if (item.IconKey is { } iconKey && resolveIcon?.Invoke(iconKey) is { } icon)
		{
			var image = new Image
			{
				Source = icon,
				Width = IconSize,
				Height = IconSize,
				Margin = new Thickness(left: 0.0, top: 0.0, right: 8.0, bottom: 0.0),
				VerticalAlignment = VerticalAlignment.Center,
			};

			DockPanel.SetDock(image, Dock.Left);
			panel.Children.Add(image);
		}

		if (!string.IsNullOrEmpty(item.TrailingText))
		{
			var trailing = new TextBlock
			{
				Text = item.TrailingText,
				Opacity = DimmedOpacity,
				Margin = new Thickness(left: 16.0, top: 0.0, right: 0.0, bottom: 0.0),
				VerticalAlignment = VerticalAlignment.Center,
			};

			DockPanel.SetDock(trailing, Dock.Right);
			panel.Children.Add(trailing);
		}

		panel.Children.Add(EmitText(item));

		if (!item.IsEnabled)
			panel.Opacity = DisabledOpacity;

		return panel;
	}

	// The label, the description and the detail sit in one clipped column, so a long text never pushes the trailing text out of the row.
	private static StackPanel EmitText(QuickPickItem item)
	{
		var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
		var line = new StackPanel { Orientation = Orientation.Horizontal };

		TextBlock label = EmitHighlighted(item.Label, item.LabelHighlights, opacity: 1.0);

		if (item.IsDeprecated)
			label.TextDecorations = TextDecorations.Strikethrough;

		line.Children.Add(label);

		if (!string.IsNullOrEmpty(item.Description))
		{
			TextBlock description = EmitHighlighted(item.Description, item.DescriptionHighlights, DimmedOpacity);

			description.Margin = new Thickness(left: 8.0, top: 0.0, right: 0.0, bottom: 0.0);
			line.Children.Add(description);
		}

		column.Children.Add(line);

		if (!string.IsNullOrEmpty(item.Detail))
			column.Children.Add(new TextBlock { Text = item.Detail, Opacity = DimmedOpacity });

		return column;
	}

	private static TextBlock EmitHighlighted(string text, IReadOnlyList<MatchRange> highlights, double opacity)
	{
		var textBlock = new TextBlock { Opacity = opacity };

		if (highlights.Count == 0)
			textBlock.Text = text;
		else
			QuickPickSeam.SetRuns(textBlock, HighlightSplitter.Split(text, highlights));

		return textBlock;
	}
}

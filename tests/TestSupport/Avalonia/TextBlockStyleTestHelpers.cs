using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Nickelony.Testing;

/// <summary>
/// Plays a host whose <c>TextBlock</c> style sets a foreground, so a test finds the text that a library control
/// leaves to the inherited foreground.
/// </summary>
internal static class TextBlockStyleTestHelpers
{
	/// <summary>The color that the host style gives every text block it reaches.</summary>
	public static Color HostColor { get; } = Colors.Magenta;

	/// <summary>Adds a <c>TextBlock</c> style with a foreground setter to the styles of the application.</summary>
	/// <returns>A scope that removes the style.</returns>
	public static IDisposable Install()
	{
		var brush = new ImmutableSolidColorBrush(HostColor);
		var style = new Style(selector => selector.OfType<TextBlock>()) { Setters = { new Setter(TextBlock.ForegroundProperty, brush) } };

		Styles styles = Application.Current!.Styles;

		styles.Add(style);

		return new Scope(styles, style);
	}

	/// <summary>Lays out a control that the headless window shows, so its text blocks exist.</summary>
	/// <param name="root">The control to lay out.</param>
	public static void LayOut(Control root) => root.UpdateLayout();

	/// <summary>Finds the text blocks below the control that draw with the color of the host style.</summary>
	/// <param name="root">The control to search, which is laid out.</param>
	/// <returns>The text blocks whose foreground is the host color, which a control that binds its own foreground has none of.</returns>
	public static IReadOnlyList<TextBlock> Offenders(Control root) =>
		[.. AvaloniaToolkitTestHost.FindVisualDescendants<TextBlock>(root).Where(static block => block.Foreground is ISolidColorBrush { Color: var color } && color == HostColor && !string.IsNullOrEmpty(block.Text))];

	private sealed class Scope(Styles styles, Style style) : IDisposable
	{
		public void Dispose() => styles.Remove(style);
	}
}

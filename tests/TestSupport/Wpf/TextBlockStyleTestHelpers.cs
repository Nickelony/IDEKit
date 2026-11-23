using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Testing;

/// <summary>
/// Finds the text that a library control leaves to the inherited foreground, which an implicit <c>TextBlock</c> style of a
/// host with a foreground setter overrides.
/// </summary>
/// <remarks>
/// <para>
/// WPF applies an implicit style to the content of a template only from the resources of the application, and an
/// application that a test creates breaks the window activation of the tests that follow it in the process. So the
/// test reads where the foreground of each text block comes from: a style setter beats a value that is inherited and
/// loses to a value that the element or its template sets, which is what a binding or a resource reference of the template does.
/// </para>
/// <para>
/// An implicit style applies to the exact type <see cref="TextBlock"/> only, so a text block of a subclass is not
/// counted, a text block without text draws nothing, and a text block whose template sets its style to <see langword="null"/>
/// takes no implicit style.
/// </para>
/// </remarks>
internal static class TextBlockStyleTestHelpers
{
	/// <summary>Stands for the host style, which a WPF test cannot install without an application.</summary>
	/// <returns>A scope that does nothing.</returns>
	public static IDisposable Install() => NullScope.Instance;

	/// <summary>Applies the templates below an element that no window shows, and lays it out, so its text blocks exist.</summary>
	/// <param name="root">The element to lay out.</param>
	/// <remarks>
	/// A control that no window shows applies the template of a nested control only when that control is applied as
	/// well, and a content presenter makes its content when it is applied.
	/// </remarks>
	public static void LayOut(FrameworkElement root)
	{
		for (int pass = 0; pass < 3; pass++)
		{
			foreach (FrameworkElement part in WpfToolkitTestHost.FindVisualDescendants<FrameworkElement>(root).ToArray())
				_ = part.ApplyTemplate();
		}

		root.Measure(new Size(width: 800.0, height: 600.0));
		root.Arrange(new Rect(x: 0.0, y: 0.0, width: 800.0, height: 600.0));
		root.UpdateLayout();
	}

	/// <summary>Finds the text blocks below the element that draw with a foreground that a host style would override.</summary>
	/// <param name="root">The element to search, which is laid out.</param>
	/// <returns>The text blocks whose foreground is inherited or comes from a style, which a control that sets its own has none of.</returns>
	public static IReadOnlyList<TextBlock> Offenders(DependencyObject root)
	{
		return
		[
			.. WpfToolkitTestHost
				.FindVisualDescendants<TextBlock>(root)
				.Where(static block => block.GetType() == typeof(TextBlock) && !string.IsNullOrEmpty(block.Text))
				.Where(static block => !IsSetByTheControl(block) && !IgnoresImplicitStyles(block)),
		];
	}

	// The values that a template or the element sets outrank an implicit style, and everything below them, an inherited value included, loses to it.
	private static bool IsSetByTheControl(TextBlock block) =>
		DependencyPropertyHelper.GetValueSource(block, TextBlock.ForegroundProperty).BaseValueSource is BaseValueSource.Local or BaseValueSource.ParentTemplate;

	// A template that sets the style of a text block to null keeps the implicit style from applying.
	private static bool IgnoresImplicitStyles(TextBlock block)
	{
		return block.Style is null
			&& DependencyPropertyHelper.GetValueSource(block, FrameworkElement.StyleProperty).BaseValueSource is BaseValueSource.Local or BaseValueSource.ParentTemplate;
	}

	private sealed class NullScope : IDisposable
	{
		internal static NullScope Instance { get; } = new();
		public void Dispose() { }
	}
}

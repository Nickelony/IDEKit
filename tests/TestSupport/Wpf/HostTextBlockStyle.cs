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
/// counted, and a text block without text draws nothing.
/// </para>
/// </remarks>
internal static class HostTextBlockStyle
{
	/// <summary>Stands for the host style, which a WPF test cannot install without an application.</summary>
	/// <returns>A scope that does nothing.</returns>
	public static IDisposable Install() => NullScope.Instance;

	/// <summary>Finds the text blocks below the element that draw with a foreground that a host style would override.</summary>
	/// <param name="root">The element to search, which is laid out.</param>
	/// <returns>The text blocks whose foreground is inherited or comes from a style, which a control that sets its own has none of.</returns>
	public static IReadOnlyList<TextBlock> Offenders(DependencyObject root) =>
		[
			.. WpfToolkitTestHost
				.FindVisualDescendants<TextBlock>(root)
				.Where(static block => block.GetType() == typeof(TextBlock) && !string.IsNullOrEmpty(block.Text))
				.Where(static block => !IsSetByTheControl(block)),
		];

	// The values that a template or the element sets outrank an implicit style, and everything below them, an inherited value included, loses to it.
	private static bool IsSetByTheControl(TextBlock block) =>
		DependencyPropertyHelper.GetValueSource(block, TextBlock.ForegroundProperty).BaseValueSource is BaseValueSource.Local or BaseValueSource.ParentTemplate;

	private sealed class NullScope : IDisposable
	{
		internal static NullScope Instance { get; } = new();

		public void Dispose() { }
	}
}

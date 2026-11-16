using System.Runtime.CompilerServices;
#if AVALONIA
using AvaloniaEdit;

namespace Nickelony.CodeKit.Editor.Avalonia.Gutter;

#else
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.Editor.Wpf.Gutter;

#endif // AVALONIA

/// <summary>
/// Gives the gutter of an editor the spacing of a code editor: padded line numbers, the number of the caret line
/// in a stronger color, and padding before the text.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The gutter is the list of margins left of the text. <see cref="Apply"/> replaces the line number
/// margin of the engine with one that pads its numbers and draws the number of the caret line in a stronger color.
/// It also removes the dotted line that follows it, and keeps a spacer that holds the text padding last in the list.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the theme defines no color for the number of the caret line, that number takes the color of the text.
/// </description>
/// </item>
/// <item>
/// <description>
/// The call survives what the engine does to the list later: a toggle of <c>ShowLineNumbers</c> creates a new
/// line number margin, and a margin that joins afterwards, such as the folding margin, is placed before the spacer.
/// </description>
/// </item>
/// <item>
/// <description>
/// The line number margin keeps the index at which the engine placed it, so a host that keeps margins at indexes
/// of its own finds them where it put them.
/// </description>
/// </item>
/// <item>
/// <description>
/// The list refuses a change that is made while it raises its change event, so the call reshapes the list
/// after the event, on the dispatcher of the editor, and no frame is drawn in between.
/// </description>
/// </item>
/// <item><description>Call it on the thread of the editor.</description></item>
/// </list>
/// </remarks>
public static class EditorGutter
{
	// The editor holds its application weakly, so a dropped editor takes its application with it.
	private static readonly ConditionalWeakTable<TextEditor, GutterController> s_applications = [];

	/// <summary>
	/// Applies the gutter spacing to an editor, or replaces the spacing that an earlier call applied.
	/// </summary>
	/// <param name="editor">The editor whose gutter is shaped.</param>
	/// <param name="options">
	/// The spacing, or <see langword="null"/> for <see cref="EditorGutterOptions.Default"/>.
	/// </param>
	/// <returns>
	/// A handle that puts the margins of the engine back when disposed; an editor that is dropped needs no disposal.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public static IDisposable Apply(TextEditor editor, EditorGutterOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		if (s_applications.TryGetValue(editor, out GutterController? earlier))
			earlier.Dispose();

		var controller = new GutterController(editor, options ?? EditorGutterOptions.Default);

		s_applications.AddOrUpdate(editor, controller);

		return controller;
	}
}

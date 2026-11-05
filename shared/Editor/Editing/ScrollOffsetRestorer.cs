#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
#else
using ICSharpCode.AvalonEdit;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif

/// <summary>Scrolls an editor to an exact offset, so code that moved the view can put it back where the user left it.</summary>
internal static class ScrollOffsetRestorer
{
	/// <summary>Scrolls the editor to the offsets.</summary>
	/// <param name="editor">The editor to scroll.</param>
	/// <param name="horizontalOffset">The distance from the left edge of the text, in device-independent units.</param>
	/// <param name="verticalOffset">The distance from the top of the text, in device-independent units.</param>
	internal static void Restore(TextEditor editor, double horizontalOffset, double verticalOffset)
	{
#if AVALONIAEDIT
		// The editor's own ScrollToVerticalOffset and ScrollToHorizontalOffset only apply its template and scroll nothing, so the offset goes
		// to the text view, which is the scrollable that the editor's scroll viewer shows.
		((IScrollable)editor.TextArea.TextView).Offset = new Vector(horizontalOffset, verticalOffset);
#else
		editor.ScrollToHorizontalOffset(horizontalOffset);
		editor.ScrollToVerticalOffset(verticalOffset);
#endif
	}
}

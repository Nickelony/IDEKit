#if AVALONIAEDIT
using Avalonia;
#else
using System.Windows;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif

/// <summary>Reports that the user pressed the code-action indicator in a <see cref="CodeActionMargin"/>.</summary>
public sealed class IndicatorPressedEventArgs : EventArgs
{
	internal IndicatorPressedEventArgs(int lineNumber, Point position, Point anchor)
	{
		LineNumber = lineNumber;
		Position = position;
		Anchor = anchor;
	}

	/// <summary>The one-based document line that carries the indicator.</summary>
	public int LineNumber { get; }

	/// <summary>The position of the press in the coordinate space of the margin.</summary>
	public Point Position { get; }

	/// <summary>The point where the default gesture anchors the menu, in the text area's coordinate space.</summary>
	/// <remarks>
	/// A host that owns the gesture passes this point to <see cref="CodeActionPresenter.TryOpenMenu(int, Point)"/> to open the same menu,
	/// or offsets it to anchor its own popup.
	/// </remarks>
	public Point Anchor { get; }
}

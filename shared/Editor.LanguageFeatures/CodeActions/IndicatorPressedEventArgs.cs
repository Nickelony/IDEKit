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
	internal IndicatorPressedEventArgs(int lineNumber, Point position)
	{
		LineNumber = lineNumber;
		Position = position;
	}

	/// <summary>The one-based document line that carries the indicator.</summary>
	public int LineNumber { get; }

	/// <summary>The position of the press in the coordinate space of the margin.</summary>
	public Point Position { get; }
}

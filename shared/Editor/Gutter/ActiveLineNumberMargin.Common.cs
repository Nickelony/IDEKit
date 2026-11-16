using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Automation;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Gutter;

#else
using System.Windows.Automation;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Gutter;

#endif // AVALONIA

/// <summary>A line number margin that draws the number of the caret line in a stronger color than the others.</summary>
/// <remarks>
/// The engine's margin has one color for every number. The stronger color is the resource
/// of the key <see cref="EditorResourceKeys.EditorSurfaceLineNumbersForegroundActive"/>, which the margin
/// resolves through itself, so a switch of the theme variant reaches it.
/// </remarks>
internal sealed partial class ActiveLineNumberMargin
{
	private static readonly Brush s_fallbackActiveBrush = new ArgbColor(A: 0xFF, R: 0x17, G: 0x11, B: 0x84).ToBrush();

	private readonly TextArea _textArea;
	private readonly ThemeResourceSource<Brush> _activeSource;

	/// <param name="textArea">The text area whose caret line the margin marks.</param>
	internal ActiveLineNumberMargin(TextArea textArea)
	{
		AutomationProperties.SetName(this, "Line numbers");

		_textArea = textArea;
		_activeSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.EditorSurfaceLineNumbersForegroundActive, s_fallbackActiveBrush);
		_activeSource.Changed += (_, _) => InvalidateVisual();
	}

	/// <summary>Reads the color the editor holds for its line numbers.</summary>
	private partial Brush GetNumberBrush();

	/// <summary>Resolves the color of the number of a line.</summary>
	/// <param name="lineNumber">The number of the line, counted from one.</param>
	internal Brush GetBrush(int lineNumber) => lineNumber == _textArea.Caret.Line ? _activeSource.Value : GetNumberBrush();

	private void ConnectCaret(bool isConnected)
	{
		if (isConnected)
			_textArea.Caret.PositionChanged += HandleCaretMoved;
		else
			_textArea.Caret.PositionChanged -= HandleCaretMoved;
	}

	private void HandleCaretMoved(object? sender, EventArgs e) => InvalidateVisual();
}

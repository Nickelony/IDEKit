#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Gutter;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Gutter;

#endif

/// <summary>A line number margin that draws the number of the caret line in a stronger color than the others.</summary>
/// <remarks>
/// The engine's margin has one color for every number. The stronger color is the resource of the key <see cref="ActiveForegroundKey"/>,
/// which the margin resolves through itself, so a switch of the theme variant reaches it; while no theme defines the key, the number takes the color
/// of the text of the editor.
/// </remarks>
internal sealed partial class ActiveLineNumberMargin
{
	// A resource cannot be null, so this brush stands for "no theme defined the key" and is never drawn.
	private static readonly Brush s_unsetBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0, r: 0, g: 0, b: 0));

	private readonly TextArea _textArea;
	private readonly ThemeResourceSource<Brush> _activeSource;

	/// <param name="textArea">The text area whose caret line the margin marks.</param>
	internal ActiveLineNumberMargin(TextArea textArea)
	{
		_textArea = textArea;
		_activeSource = new ThemeResourceSource<Brush>(this, ActiveForegroundKey, s_unsetBrush);
		_activeSource.Changed += (_, _) => InvalidateVisual();
	}

#if AVALONIAEDIT
	/// <summary>The key of the color of the number of the caret line.</summary>
	internal static string ActiveForegroundKey { get; } = "EditorSurfaceLineNumbersForegroundActive";
#else
	/// <summary>The key of the color of the number of the caret line.</summary>
	internal static ComponentResourceKey ActiveForegroundKey { get; } = new(typeof(EditorSurface), "EditorSurfaceLineNumbersForegroundActive");
#endif // AVALONIAEDIT

	/// <summary>
	/// Reads the color of the text of the editor, which the margin uses for the number of the caret line while no theme
	/// defines <see cref="ActiveForegroundKey"/>.
	/// </summary>
	private partial Brush GetTextBrush();

	/// <summary>Reads the color the editor holds for its line numbers.</summary>
	private partial Brush GetNumberBrush();

	/// <summary>Resolves the color of the number of a line.</summary>
	/// <param name="lineNumber">The number of the line, counted from one.</param>
	internal Brush GetBrush(int lineNumber)
	{
		if (lineNumber != _textArea.Caret.Line)
			return GetNumberBrush();

		return ReferenceEquals(_activeSource.Value, s_unsetBrush) ? GetTextBrush() : _activeSource.Value;
	}

	private void ConnectCaret(bool isConnected)
	{
		if (isConnected)
			_textArea.Caret.PositionChanged += HandleCaretMoved;
		else
			_textArea.Caret.PositionChanged -= HandleCaretMoved;
	}

	private void HandleCaretMoved(object? sender, EventArgs e) => InvalidateVisual();
}

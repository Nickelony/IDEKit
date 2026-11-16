using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using AvaloniaEdit;
using AvaloniaEdit.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Gutter;

/// <summary>
/// Creates and binds the margins that the engine creates for itself, which the gutter replaces and puts back.
/// </summary>
internal static class GutterSeam
{
	/// <summary>
	/// Makes the line numbers take the color the editor holds for them, as the engine does for its own line
	/// number margin.
	/// </summary>
	internal static void BindLineNumbersForeground(LineNumberMargin margin, TextEditor editor) =>
		margin.Bind(TextBlock.ForegroundProperty, editor.GetObservable(TextEditor.LineNumbersForegroundProperty));

	/// <summary>Creates the line number margin that the engine creates when the editor shows line numbers.</summary>
	internal static LineNumberMargin CreatePlainLineNumbers(TextEditor editor)
	{
		var margin = new LineNumberMargin { Margin = editor.LineNumbersMargin };

		BindLineNumbersForeground(margin, editor);

		return margin;
	}

	/// <summary>Creates the dotted line that the engine draws right of its line numbers.</summary>
	internal static Control CreateSeparator(TextEditor editor)
	{
		var line = (Line)DottedLineMargin.Create();

		line.Bind(Shape.StrokeProperty, editor.GetObservable(TextEditor.LineNumbersForegroundProperty));

		return line;
	}
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Shapes;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Gutter;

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
		margin.SetBinding(Control.ForegroundProperty, CreateForegroundBinding(editor));

	/// <summary>Creates the line number margin that the engine creates when the editor shows line numbers.</summary>
	internal static LineNumberMargin CreatePlainLineNumbers(TextEditor editor)
	{
		var margin = new LineNumberMargin();

		BindLineNumbersForeground(margin, editor);

		return margin;
	}

	/// <summary>Creates the dotted line that the engine draws right of its line numbers.</summary>
	internal static UIElement CreateSeparator(TextEditor editor)
	{
		var line = (Line)DottedLineMargin.Create();

		line.SetBinding(Shape.StrokeProperty, CreateForegroundBinding(editor));

		return line;
	}

	private static Binding CreateForegroundBinding(TextEditor editor) => new(nameof(TextEditor.LineNumbersForeground)) { Source = editor };
}

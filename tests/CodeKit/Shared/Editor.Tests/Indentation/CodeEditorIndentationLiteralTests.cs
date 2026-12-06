#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Indentation;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Wpf.Indentation;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the conversion of an editor's indentation that leaves the lines of a multi-line string alone.
/// </summary>
[STATestClass]
public sealed class CodeEditorIndentationLiteralTests
{
	// Lines 3 and 4 begin inside the long string.
	private const string TabIndented = "function f()\n\tlocal s = [[\n\t\tinside\n\t]]\n\treturn s\nend\n";
	private const string SpaceIndented = "function f()\n    local s = [[\n        inside\n    ]]\n    return s\nend\n";

	private static readonly IndentationConversionOptions s_stringLines = new()
	{
		LiteralLineNumbers = new HashSet<int> { 3, 4 },
	};

	private static TextEditor CreateEditor(string text)
	{
		TextEditor editor = TestHost.CreateEditor(text);
		editor.Options.IndentationSize = 4;
		editor.Document.UndoStack.ClearAll();

		return editor;
	}

	[TestMethod]
	public void ConvertIndentationToSpaces_LinesInsideAString_KeepTheirTabs()
	{
		TextEditor editor = CreateEditor(TabIndented);

		IndentationConversionPlan plan = editor.GetCodeEditor().ConvertIndentationToSpaces(s_stringLines, IndentationCaretMode.Anchored);

		Assert.AreEqual("function f()\n    local s = [[\n\t\tinside\n\t]]\n    return s\nend\n", editor.Text);
		Assert.AreEqual(2, plan.KeptLineCount);
		Assert.IsTrue(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_LinesInsideAString_KeepTheirSpaces()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		IndentationConversionPlan plan = editor.GetCodeEditor().ConvertIndentationToTabs(s_stringLines, IndentationCaretMode.Anchored);

		Assert.AreEqual("function f()\n\tlocal s = [[\n        inside\n    ]]\n\treturn s\nend\n", editor.Text);
		Assert.AreEqual(2, plan.KeptLineCount);
		Assert.IsFalse(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ResizeIndentation_LinesInsideAString_KeepTheirIndentation()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		IndentationConversionPlan plan = editor.GetCodeEditor().ResizeIndentation(currentSize: 4, newSize: 2, s_stringLines);

		Assert.AreEqual("function f()\n  local s = [[\n        inside\n    ]]\n  return s\nend\n", editor.Text);
		Assert.AreEqual(2, plan.KeptLineCount);
		Assert.AreEqual(2, editor.Options.IndentationSize);
	}

	[TestMethod]
	public void ConvertIndentation_ToSpacesAndBack_LeavesTheStringTextUnchanged()
	{
		TextEditor editor = CreateEditor(TabIndented);

		editor.GetCodeEditor().ConvertIndentationToSpaces(s_stringLines, IndentationCaretMode.Anchored);
		editor.GetCodeEditor().ConvertIndentationToTabs(s_stringLines, IndentationCaretMode.Anchored);

		Assert.AreEqual(TabIndented, editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToSpaces_ConversionIsOneUndoStep()
	{
		TextEditor editor = CreateEditor(TabIndented);

		editor.GetCodeEditor().ConvertIndentationToSpaces(s_stringLines, IndentationCaretMode.Anchored);
		editor.Document.UndoStack.Undo();

		Assert.AreEqual(TabIndented, editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_BlockAtRisk_ChangesNeitherTheTextNorTheOptions()
	{
		const string text = "if x:\n      if y:\n            z = 1\n";
		TextEditor editor = CreateEditor(text);
		editor.Options.ConvertTabsToSpaces = true;

		IndentationConversionPlan plan = editor
			.GetCodeEditor()
			.ConvertIndentationToTabs(new IndentationConversionOptions { BlockWords = new HashSet<string> { "if" } }, IndentationCaretMode.Anchored);

		Assert.AreEqual(2, plan.BlockAtRiskLineNumber);
		Assert.AreEqual(text, editor.Text);
		Assert.IsTrue(editor.Options.ConvertTabsToSpaces);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ConvertIndentationToSpaces_BlockAtRisk_ChangesNeitherTheTextNorTheOptions()
	{
		const string text = "def f():\n    \tx = 1\n";
		TextEditor editor = CreateEditor(text);
		editor.Options.ConvertTabsToSpaces = false;

		IndentationConversionPlan plan = editor
			.GetCodeEditor()
			.ConvertIndentationToSpaces(
				new IndentationConversionOptions { BlockWords = new HashSet<string> { "def" } },
				IndentationCaretMode.Anchored
			);

		Assert.IsTrue(plan.IsRefused);
		Assert.AreEqual(text, editor.Text);
		Assert.IsFalse(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ConvertIndentation_NullOptions_MeanTheDefaultAndConvertEveryLine()
	{
		TextEditor editor = CreateEditor("a\n\tb\n");

		IndentationConversionPlan toSpaces = editor.GetCodeEditor().ConvertIndentationToSpaces(options: null);

		Assert.AreEqual("a\n    b\n", editor.Text);
		Assert.AreEqual(0, toSpaces.KeptLineCount);

		IndentationConversionPlan resized = editor.GetCodeEditor().ResizeIndentation(currentSize: 4, newSize: 2, options: null);

		Assert.AreEqual("a\n  b\n", editor.Text);
		Assert.HasCount(1, resized.Edits);
	}

	[TestMethod]
	public void ConvertIndentationToSpaces_DefaultOptions_ConvertsLikeTheOverloadWithoutOptions()
	{
		TextEditor withOptions = CreateEditor(TabIndented);
		TextEditor without = CreateEditor(TabIndented);

		withOptions.GetCodeEditor().ConvertIndentationToSpaces(IndentationConversionOptions.Default, IndentationCaretMode.Anchored);
		without.GetCodeEditor().ConvertIndentationToSpaces();

		Assert.AreEqual(without.Text, withOptions.Text);
	}
}

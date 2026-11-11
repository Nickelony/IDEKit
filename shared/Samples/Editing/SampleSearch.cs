using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.Commands;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif

namespace Nickelony.Samples;

/// <summary>Wires the find controller and the find bar of <c>Nickelony.CodeKit.Editor</c> to one editor.</summary>
internal sealed class SampleSearch
{
	private readonly TextEditor _editor;
	private readonly FindController _controller = new();

	/// <param name="editor">The editor whose text is searched.</param>
	/// <param name="theme">The look of the find bar and its match highlights.</param>
	internal SampleSearch(TextEditor editor, SampleTheme theme)
	{
		_editor = editor;

		// The bar is routed by the sample's key bindings, so a person can rebind its strokes.
		Bar = new FindBar(editor) { HandlesEditorKeys = false };

		ApplyTheme(theme);
	}

	/// <summary>The find bar of the editor, which the window puts over the editor.</summary>
	internal FindBar Bar { get; }

	/// <summary>Gives the find bar and its match highlights the colors of the theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		EditorVisualPalette palette = SampleVisualPalettes.Create(theme);
		FindMatchRenderer renderer = Bar.Renderer;

		palette.Apply(Bar);
		palette.Apply(renderer);

		_editor.TextArea.TextView.InvalidateLayer(renderer.Layer);
	}

	/// <summary>Opens the find bar on the editor, starting from the search of the workbench, and focuses its query box.</summary>
	internal void OpenBar(SampleSearchOptions search, string replacement, bool showReplace)
	{
		if (search.FindText.Length > 0)
			Bar.Query = search.ToFindQuery();

		Bar.ReplaceText = replacement;
		Bar.Open(showReplace);
	}

	/// <summary>Selects the next match after the selection, wrapping to the start of the text, and reports whether a match exists.</summary>
	internal bool FindNext(SampleSearchOptions options) => Select(Load(options).MoveToNext(ReadSelection()));

	/// <summary>Selects the match before the selection, wrapping to the end of the text, and reports whether a match exists.</summary>
	internal bool FindPrevious(SampleSearchOptions options) => Select(Load(options).MoveToPrevious(ReadSelection()));

	/// <summary>Returns the range of every match, in text order.</summary>
	internal IReadOnlyList<TextRange> FindAll(SampleSearchOptions options) => FindAll(_editor.Text, options);

	/// <summary>Returns the range of every match in a text, such as a file that no tab shows, in text order.</summary>
	internal static IReadOnlyList<TextRange> FindAll(string text, SampleSearchOptions options) =>
		Require(new FindController { Text = text, Query = options.ToFindQuery() }).Matches;

	/// <summary>Replaces every match as one undo step and returns how many matches it replaced.</summary>
	internal int ReplaceAll(SampleSearchOptions options, string replacement)
	{
		FindController controller = Load(options);

		controller.ReplaceText = replacement;

		IReadOnlyList<TextIncrementalEdit> edits = controller.GetReplaceAllEdits();

		if (edits.Count > 0)
			new TextEditorEditTarget(_editor).Apply(TextEditKernel.Prepare(new StringTextSnapshot(controller.Text), edits).Edits);

		return edits.Count;
	}

	private FindController Load(SampleSearchOptions options)
	{
		_controller.Text = _editor.Text;
		_controller.Query = options.ToFindQuery();

		return Require(_controller);
	}

	// A pattern that does not parse or that backtracks past the timeout ends the run as unavailable with the reason, and not as a fault of the sample.
	private static FindController Require(FindController controller)
	{
		return controller.FailureKind switch
		{
			FindFailureKind.None => controller,
			FindFailureKind.TimedOut => throw new CommandUnavailableException("The search took too long. Use a simpler pattern."),
			_ => throw new CommandUnavailableException($"The search pattern is not valid: {controller.FailureMessage}"),
		};
	}

	private TextRange ReadSelection() => new(_editor.SelectionStart, _editor.SelectionLength);

	private bool Select(TextRange? match)
	{
		if (match is not { } range)
			return false;

		_editor.Select(range.Offset, range.Length);
		_editor.ScrollToLine(_editor.Document.GetLineByOffset(range.Offset).LineNumber);

		return true;
	}
}

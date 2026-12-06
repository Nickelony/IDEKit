using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Formatting;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Languages;
using Nickelony.CodeKit.Editor.LineEditing;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.AutoClosing;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.Zoom;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.AutoClosing;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Nickelony.CodeKit.Editor.Wpf.Zoom;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>
/// Wires typing assistance and text commands to one editor: auto-closing pairs, indentation,
/// line comments and formatting.
/// </summary>
internal sealed class SampleEditingFeatures : IDisposable
{
	private static readonly CommentSyntax s_cSharpComments = new(
		"//",
		new BlockCommentSyntax("/*", "*/"),

		StringLiteralStyles.DoubleQuoted
			| StringLiteralStyles.SingleQuoted
			| StringLiteralStyles.VerbatimDoubleQuoted
			| StringLiteralStyles.TripleDoubleQuoted
	);

	private static readonly CommentSyntax s_visualBasicComments = new("'", null, StringLiteralStyles.DoubleQuoted);

	private readonly TextEditor _editor;
	private readonly CodeEditor _codeEditor;
	private readonly AutoClosingService _autoClosing = new();
	private readonly LineCommentService _lineComments = new();
	private readonly BlockCommentService _blockComments = new();
	private readonly DocumentFormatterService _formatting = new();

	private readonly WheelZoomSession _zoom;
	private readonly PasteReindentSession _pasteReindent;

	private IIndentationPolicy _policy = new PreviousLineIndentationPolicy();
	private bool _isPasteReindentEnabled = true;
	private CommentSyntax _comments;
	private IndentationDetection _detection;
	private bool _isIndentationChosen;

	private AutoClosingOptions _autoClosingOptions = AutoClosingOptions.Default;

	private CommentSyntax _scopeSyntax;
	private ITextSnapshot? _scopeSnapshot;
	private AutoClosingScopeProbe? _scopeProbe;

	/// <param name="editor">The editor control the features serve.</param>
	/// <param name="kind">
	/// The language of the document, which selects the comment syntax and the indentation rules.
	/// </param>
	internal SampleEditingFeatures(TextEditor editor, SampleDocumentKind kind)
	{
		_editor = editor;
		_codeEditor = editor.GetCodeEditor();

		_zoom = new WheelZoomSession(editor);
		_zoom.FontSizeChanged += (_, _) => Zoomed?.Invoke(this, EventArgs.Empty);

		_pasteReindent = new PasteReindentSession(editor);

		ApplyKind(kind);

		_editor.TextArea.TextEntering += (_, e) => _autoClosing.HandleTextEntering(_editor, e, _autoClosingOptions);
#if AVALONIA
		_editor.AddHandler(
			InputElement.KeyDownEvent,
			(_, e) => _autoClosing.TryDeletePair(_editor, e, _autoClosingOptions),
			RoutingStrategies.Tunnel
		);
#else
		_editor.PreviewKeyDown += (_, e) => _autoClosing.TryDeletePair(_editor, e, _autoClosingOptions);
#endif
	}

	/// <summary>
	/// The comment and string syntax of a language, or <see langword="null"/> for a document that holds no code,
	/// such as JSON or Markdown.
	/// </summary>
	/// <remarks>
	/// The syntax of Lua is the one its language configuration file declares, and the syntax of the other languages
	/// is set in code.
	/// </remarks>
	internal static CommentSyntax? CodeSyntaxOf(SampleDocumentKind kind)
	{
		return kind switch
		{
			SampleDocumentKind.Lua => SampleLanguages.Shared.ConfigurationOf(kind)?.Comments,
			SampleDocumentKind.CSharp => s_cSharpComments,
			SampleDocumentKind.VisualBasic => s_visualBasicComments,
			_ => null,
		};
	}

	/// <summary>
	/// Selects the comment syntax, the auto-closing pairs and the indentation rules of a language, which a rename
	/// to another extension changes.
	/// </summary>
	internal void ApplyKind(SampleDocumentKind kind)
	{
		LanguageConfiguration? configuration = SampleLanguages.Shared.ConfigurationOf(kind);

		// The line comment commands work in any document, so a document that holds no code toggles the comments of Lua.
		_comments = CodeSyntaxOf(kind) ?? SampleLanguages.Shared.ConfigurationOf(SampleDocumentKind.Lua)?.Comments ?? default;

		// A Markdown or JSON document holds no code, so its text has no scopes to stay out of.
		_scopeSyntax = CodeSyntaxOf(kind) ?? default;
		_scopeProbe = null;

		// A language with a configuration file takes its pairs from the file, and the others keep the pairs set here.
		_autoClosingOptions = configuration?.CreateAutoClosingOptions() ?? CreateAutoClosingOptions();

		IIndentationPolicy policy = configuration?.CreateIndentationPolicy() ?? new PreviousLineIndentationPolicy();

		// Enter continues a comment in a language that has comments, and a Markdown or JSON document has none.
		if (CodeSyntaxOf(kind) is { } syntax)
			policy = new CommentContinuationPolicy(policy, syntax);

		_editor.TextArea.IndentationStrategy = new PolicyIndentationStrategy(_editor.Options, policy);

		// A paste, and a line that a command starts, take the indentation from the same policy as Enter.
		_policy = policy;
		_pasteReindent.IndentationPolicy = policy;
	}

	/// <summary>Stops the wheel zoom and the re-indentation of pastes.</summary>
	public void Dispose()
	{
		_zoom.Dispose();
		_pasteReindent.Dispose();
	}

	/// <summary>Raised after the mouse wheel with Ctrl held changed the font size of the editor.</summary>
	internal event EventHandler? Zoomed;

	/// <summary>Whether a pasted block of lines moves to the indentation of the place it was pasted at.</summary>
	internal bool IsPasteReindentEnabled
	{
		get => _isPasteReindentEnabled;
		set
		{
			_isPasteReindentEnabled = value;
			_pasteReindent.IsEnabled = value;
		}
	}

	private AutoClosingOptions CreateAutoClosingOptions()
	{
		return new AutoClosingOptions
		{
			// A quote stays out of a string and a comment, so an apostrophe typed in a comment closes nothing.
			Pairs =
			[
				AutoClosingPair.Parentheses,
				AutoClosingPair.SquareBrackets,
				AutoClosingPair.Braces,

				AutoClosingPair.DoubleQuotes with
				{
					NotIn = AutoClosingScopeKinds.StringLiteral | AutoClosingScopeKinds.Comment,
				},

				AutoClosingPair.SingleQuotes with
				{
					NotIn = AutoClosingScopeKinds.StringLiteral | AutoClosingScopeKinds.Comment,
				},
			],

			// A closing character skips or deletes with its opener only when this service inserted the pair.
			ClosingTextSkipTracking = AutoClosingTrackingMode.TrackedOnly,
			PairDeletionTracking = AutoClosingTrackingMode.TrackedOnly,
			// A pair wraps a selection when its WrapSelection is set.
			SurroundMode = AutoClosingSurroundMode.LanguageDefined,
			GetScopeAt = GetScopeAt,
		};
	}

	private AutoClosingScopeKinds GetScopeAt(ITextSnapshot snapshot, int offset)
	{
		// A probe scans the caret's line once, and the questions of one keystroke all read the same snapshot.
		if (_scopeProbe is null || !ReferenceEquals(_scopeSnapshot, snapshot))
		{
			_scopeSnapshot = snapshot;
			_scopeProbe = new AutoClosingScopeProbe(snapshot, _scopeSyntax);
		}

		return _scopeProbe.GetScopeAt(offset);
	}

	/// <summary>
	/// Comments the selected lines, or uncomments them when every one is already commented; the delimiters line up.
	/// </summary>
	internal void ToggleLineComment()
	{
		_lineComments.ApplyEdit(
			editor: _codeEditor,
			syntax: _comments,
			action: LineCommentActionKind.Toggle,
			placement: LineCommentPlacementMode.AtMinimumIndentation
		);
	}

	/// <summary>
	/// Wraps the selection in a block comment, or removes the block comment around it; a language with only line
	/// comments comments the lines.
	/// </summary>
	internal void ToggleBlockComment() => _blockComments.ApplyEdit(_codeEditor, _comments);

	/// <summary>
	/// Duplicates, moves, joins, deletes or starts lines, deletes to the end of a line, or toggles case,
	/// as one undo step; a collapsed fold counts as one line.
	/// </summary>
	/// <returns>Whether the text changed.</returns>
	internal bool EditLines(LineEditKind kind) => _codeEditor.ApplyLineEdit(kind, indentationPolicy: _policy);

	/// <summary>
	/// Cuts the text from the caret to the end of its line, or the line break when the caret is at the end,
	/// to the clipboard.
	/// </summary>
	/// <returns>Whether anything was cut.</returns>
	internal bool CutToLineEnd()
	{
		int caret = _editor.CaretOffset;

		var request = new LineEditRequest(
			_codeEditor.CaptureSnapshot(),
			new EditorSelection(caret, new TextRange(caret, 0)),
			LineEditKind.DeleteToLineEnd
		);

		if (!LineEditPlanner.TryPlan(request, out LineEditPlan plan))
			return false;

		// The engine cuts the selection to its clipboard and deletes it in one undo step, so the plan only says what to select.
		TextRange range = plan.Edits[0].Range;

		_editor.Select(range.Offset, range.Length);
		_editor.Cut();

		return true;
	}

	/// <summary>Moves the caret to the partner of the bracket it touches.</summary>
	/// <returns>Whether the caret moved.</returns>
	internal bool MoveToMatchingBracket() => _codeEditor.MoveToMatchingBracket(_scopeSyntax);

	/// <summary>Trims the trailing whitespace of every line as one undo step.</summary>
	internal void TrimTrailingWhitespace() => _formatting.FormatDocument(_codeEditor, TrimTrailingWhitespaceFormatter.Instance);

	/// <summary>
	/// Applies the final newline, the trim that spares the caret's line and the line terminators of a save
	/// as one undo step.
	/// </summary>
	/// <returns>Whether the text changed.</returns>
	internal bool ApplySavePass(SavePassOptions options) => _codeEditor.ApplySavePass(options);

	/// <summary>
	/// Sets the editor's indentation to the one the text shows, and to spaces of <paramref name="defaultSize"/> columns
	/// for what it does not show.
	/// </summary>
	/// <param name="defaultSize">The number of spaces of one level in a text that shows no size.</param>
	internal void DetectIndentation(int defaultSize)
	{
		_detection = _codeEditor.ApplyDetectedIndentation(defaultInsertSpaces: true, defaultSize);
		_isIndentationChosen = false;
	}

	/// <summary>
	/// Describes the indentation of the editor for the status bar: the number of spaces of one level, or the width
	/// of a tab.
	/// </summary>
	internal string DescribeIndentation() =>
		_editor.Options.ConvertTabsToSpaces ? $"Spaces: {_editor.Options.IndentationSize}" : $"Tab Size: {_editor.Options.IndentationSize}";

	/// <summary>
	/// Says where the indentation of the editor comes from: the file, the defaults of the settings, or a choice made
	/// for this tab.
	/// </summary>
	internal string DescribeIndentationSource()
	{
		if (_isIndentationChosen)
			return "Chosen for this tab";

		return (_detection.InsertSpacesDetected, _detection.SizeDetected) switch
		{
			(true, true) => "Detected from the file: the style and the size",
			(true, false) => "Detected from the file: the style; the size is the tab size of the settings",
			(false, true) => "Detected from the file: the size; the style is the default, spaces",
			_ => "The file shows no indentation, so the defaults apply: spaces, with the tab size of the settings",
		};
	}

	/// <summary>
	/// Whether the editor indents with spaces or with a tab as given, and with the given number of columns per level.
	/// </summary>
	internal bool UsesIndentation(bool insertSpaces, int size) =>
		_editor.Options.ConvertTabsToSpaces == insertSpaces && _editor.Options.IndentationSize == size;

	/// <summary>Sets what the Tab key inserts and how wide a level is, without touching the text.</summary>
	internal void UseIndentation(bool insertSpaces, int size)
	{
		_editor.Options.ConvertTabsToSpaces = insertSpaces;
		_editor.Options.IndentationSize = size;

		_isIndentationChosen = true;
	}

	/// <summary>
	/// Gives this editor the indentation of another editor of the same document, which received the same text.
	/// </summary>
	internal void FollowIndentation(SampleEditingFeatures other)
	{
		UseIndentation(other._editor.Options.ConvertTabsToSpaces, other._editor.Options.IndentationSize);

		_isIndentationChosen = other._isIndentationChosen;
		_detection = other._detection;
	}

	/// <summary>
	/// The lines that begin inside a string, or <see langword="null"/> for a document with no grammar or one whose grammar has not read
	/// the whole text yet.
	/// </summary>
	/// <remarks>The indentation of such a line is the string's own, so a conversion of the indentation leaves it as it is.</remarks>
	internal Func<IReadOnlySet<int>?>? LiteralLineNumbers { get; init; }

	/// <summary>
	/// Converts the leading tabs to spaces as one undo step, leaving the lines inside a string, and makes the editor
	/// insert spaces.
	/// </summary>
	/// <returns>Whether any line changed.</returns>
	internal bool ConvertIndentationToSpaces()
	{
		IndentationConversionPlan plan = _codeEditor.ConvertIndentationToSpaces(ConversionOptions(), IndentationCaretMode.VisualColumn);
		_isIndentationChosen = true;

		return plan.Edits.Count > 0;
	}

	/// <summary>
	/// Converts the leading runs of spaces that fill a tab stop to tabs as one undo step, leaving the lines
	/// inside a string, and makes the editor insert tabs.
	/// </summary>
	/// <returns>Whether any line changed.</returns>
	internal bool ConvertIndentationToTabs()
	{
		IndentationConversionPlan plan = _codeEditor.ConvertIndentationToTabs(ConversionOptions(), IndentationCaretMode.VisualColumn);
		_isIndentationChosen = true;

		return plan.Edits.Count > 0;
	}

	// A document whose grammar has not read the text yet converts every line, as a document with no grammar does.
	private IndentationConversionOptions ConversionOptions() =>
		LiteralLineNumbers?.Invoke() is { } lineNumbers ? new IndentationConversionOptions { LiteralLineNumbers = lineNumbers } : IndentationConversionOptions.Default;

	/// <summary>
	/// Gives the space indentation the text shows the number of columns per level that the editor uses,
	/// as one undo step.
	/// </summary>
	/// <returns>
	/// Whether any line changed: it does not when the text shows no space indentation, or shows the size
	/// the editor uses.
	/// </returns>
	internal bool ReindentSpaces()
	{
		int newSize = _editor.Options.IndentationSize;
		IndentationDetection shown = IndentationDetector.Detect(_editor.Text, defaultInsertSpaces: true, newSize);

		if (!shown.SizeDetected || shown.Size == newSize)
			return false;

		bool changed = _codeEditor.ResizeIndentation(shown.Size, newSize);
		_isIndentationChosen = true;

		return changed;
	}
}

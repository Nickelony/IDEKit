using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Indentation;

#else
using System.Windows;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Indentation;

#endif // AVALONIA

/// <summary>Moves a block that is pasted into an editor to the indentation of the place it was pasted at.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The paste of the engine inserts the text, and the re-indentation follows inside the undo step of the paste,
/// so one undo removes both.
/// </description>
/// </item>
/// <item>
/// <description>
/// The rules are those of <see cref="PasteReindentPlanner"/>, and the editor's indentation settings give the unit
/// and the tab size.
/// </description>
/// </item>
/// <item>
/// <description>
/// The engines raise no event with the range that a paste inserted. The handler therefore reads the last change
/// of the document, and re-indents only when that change inserted the text of the paste, so a paste that the engine
/// turned into other text is left as it is.
/// </description>
/// </item>
/// <item>
/// <description>
/// AvalonEdit raises <c>DataObject.Pasting</c> before the paste, and the handler works on the next turn
/// of the dispatcher. AvaloniaEdit raises <c>TextPasted</c> after the paste.
/// </description>
/// </item>
/// <item>
/// <description>Create the handler on the thread of the editor, and dispose it before the editor goes.</description>
/// </item>
/// </list>
/// </remarks>
public sealed class PasteReindentSubscription : IDisposable
{
	private readonly TextEditor _editor;

	private TextDocument? _document;

	private int _changeCount;
	private int _lastOffset;
	private int _lastInsertionLength;

	private bool _isDisposed;

#if !AVALONIA
	private int _changeCountBeforePaste;
	private string? _pastedText;
#endif

	/// <param name="editor">The editor whose pastes are re-indented.</param>
	/// <param name="indentationPolicy">
	/// The policy that decides the indentation of the line a paste starts on, or <see langword="null"/> for none.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public PasteReindentSubscription(TextEditor editor, IIndentationPolicy? indentationPolicy = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;
		IndentationPolicy = indentationPolicy;

		editor.DocumentChanged += HandleDocumentChanged;
		Watch(editor.Document);

#if AVALONIA
		editor.TextArea.TextPasted += HandleTextPasted;
#else
		DataObject.AddPastingHandler(editor.TextArea, HandlePasting);
#endif
	}

	/// <summary>
	/// The policy that decides the indentation of the line a paste starts on, or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// A host that changes the policy of the editor, for example for another language, assigns the new
	/// one here too. A policy that keeps a line, such as one inside a multi-line string, keeps a paste into it.
	/// </remarks>
	public IIndentationPolicy? IndentationPolicy { get; set; }

	/// <summary>Whether a paste is re-indented; the default is <see langword="true"/>.</summary>
	public bool IsEnabled { get; set; } = true;

	/// <summary>Stops re-indenting the pastes of the editor.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_editor.DocumentChanged -= HandleDocumentChanged;
		Watch(null);

#if AVALONIA
		_editor.TextArea.TextPasted -= HandleTextPasted;
#else
		DataObject.RemovePastingHandler(_editor.TextArea, HandlePasting);
#endif
	}

	private void HandleDocumentChanged(object? sender, EventArgs e) => Watch(_editor.Document);

	private void Watch(TextDocument? document)
	{
		if (_document is not null)
			_document.Changed -= HandleChanged;

		_document = document;

		if (document is not null)
			document.Changed += HandleChanged;
	}

	private void HandleChanged(object? sender, DocumentChangeEventArgs e)
	{
		_changeCount++;
		_lastOffset = e.Offset;
		_lastInsertionLength = e.InsertionLength;
	}

#if AVALONIA
	private void HandleTextPasted(object? sender, TextEventArgs e) => Reindent(e.Text);
#else
	private void HandlePasting(object sender, DataObjectPastingEventArgs e)
	{
		_pastedText = e.DataObject.GetData(DataFormats.UnicodeText) as string;
		_changeCountBeforePaste = _changeCount;

		// The engine pastes right after this event, so the next turn of the dispatcher runs after the paste.
		_ = _editor.Dispatcher.BeginInvoke(
			DispatcherPriority.Send,

			new Action(() =>
			{
				// A paste that changed the document once is the one that this handler can place.
				if (_changeCount == _changeCountBeforePaste + 1)
					Reindent(_pastedText);
			})
		);
	}
#endif // AVALONIA

	private void Reindent(string? pastedText)
	{
		if (!IsEnabled || _isDisposed || pastedText is null || _document is not { } document || _lastInsertionLength == 0)
			return;

		int offset = _lastOffset;
		int length = _lastInsertionLength;

		if (offset < 0 || offset + length > document.TextLength || !IsSameText(document.GetText(offset, length), pastedText))
			return;

		// The edit joins the undo step of the paste, so one undo takes both back.
		document.UndoStack.StartContinuedUndoGroup(UndoGroupDescriptor.Continuation);

		try
		{
			_ = _editor.GetCodeEditor().ReindentPastedText(new TextRange(offset, length), IndentationPolicy);
		}
		finally
		{
			document.UndoStack.EndUndoGroup();
		}
	}

	// The engine writes the pasted line breaks as the terminator of the document, so the comparison ignores which terminator a text has.
	private static bool IsSameText(string inserted, string pasted)
	{
		return string.Equals(
			LineTerminatorNormalizer.NormalizeToLineFeeds(inserted),
			LineTerminatorNormalizer.NormalizeToLineFeeds(pasted),
			StringComparison.Ordinal
		);
	}
}

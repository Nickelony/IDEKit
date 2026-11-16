using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.LinkedEditing;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.LinkedEditing;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="LinkedEditingController"/> that writes an edit of one linked range of an editor's document
/// into the others.
/// </summary>
/// <remarks>
/// The controller reads the text and the caret of the editor and runs on the editor's dispatcher, so it must be created
/// on the editor's thread.
/// </remarks>
public static class LinkedEditingControllerFactory
{
	/// <summary>
	/// Creates a controller that shades the ranges that change together
	/// with the one at the caret of <paramref name="editor"/>, and keeps their content equal as the user types.
	/// </summary>
	/// <param name="editor">The editor whose text and caret the controller reads and whose document it edits.</param>
	/// <param name="documentUri">
	/// The document whose ranges the controller links: the URI that each request carries.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="configureRenderer">
	/// Configures the renderer that shades
	/// the linked ranges, for example its <see cref="DocumentHighlightRenderer.TextBrush"/>, before the controller asks
	/// for the first ranges, or <see langword="null"/> to keep its defaults.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the renderer from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The controller asks <paramref name="provider"/> for the ranges that change together. It reads a change
	/// of the document after the whole update that holds it ended and before the update closes its undo step,
	/// so the edit of the user and the edits that the controller writes into the other ranges are one undo step.
	/// A move of the caret during the update waits for the change, so the linked ranges are current when the controller
	/// compares them with the caret.
	/// </para>
	/// <para>
	/// When the editor replaces its document, the controller ends the linking and then neither asks
	/// nor writes anything, so a host recreates it, as <see cref="LinkedEditingController.HandleDocumentReplaced"/> says.
	/// </para>
	/// </remarks>
	public static LinkedEditingController Create(
		TextEditor editor,
		DocumentUri documentUri,
		ILinkedEditingRangeProvider provider,
		Action<DocumentHighlightRenderer>? configureRenderer = null,
		LinkedEditingControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		TextArea textArea = editor.TextArea;
		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		var renderer = new DocumentHighlightRenderer(textArea.TextView);

		configureRenderer?.Invoke(renderer);

		LinkedEditingController? controller = null;
		TextDocument? document = null;

		var changes = new List<TextIncrementalEdit>();

		bool isUpdating = false;
		bool caretMovedWhileUpdating = false;

		void HandleUpdateStarted(object? sender, EventArgs e)
		{
			isUpdating = true;
			changes.Clear();
		}

		// An update that changed no text raises no text change, so the caret move that waited for it is delivered here.
		void HandleUpdateFinished(object? sender, EventArgs e)
		{
			isUpdating = false;

			if (!caretMovedWhileUpdating)
				return;

			caretMovedWhileUpdating = false;
			controller?.HandleCaretMoved();
		}

		void HandleChanged(object? sender, DocumentChangeEventArgs e) =>
			changes.Add(new TextIncrementalEdit(new TextRange(e.Offset, e.RemovalLength), e.InsertedText.Text));

		// The update still holds its undo step here, so the edits of the controller join the edit of the user. Those edits raise their own change
		// events, which the clear after the call drops, and the caret waits here too so the controller reads the text before the caret.
		void HandleTextChanged(object? sender, EventArgs e)
		{
			TextIncrementalEdit[] read = [.. changes];
			bool caretMoved = caretMovedWhileUpdating;

			caretMovedWhileUpdating = false;

			if (read.Length == 1)
				controller?.HandleTextChanged(read[0]);
			else if (read.Length > 1)
				controller?.HandleTextChanged();

			if (caretMoved)
				controller?.HandleCaretMoved();

			changes.Clear();
		}

		void HandleCaretMoved(object? sender, EventArgs e)
		{
			if (isUpdating)
				caretMovedWhileUpdating = true;
			else
				controller?.HandleCaretMoved();
		}

		void Attach(TextDocument? next)
		{
			if (document is not null)
			{
				document.UpdateStarted -= HandleUpdateStarted;
				document.UpdateFinished -= HandleUpdateFinished;
				document.Changed -= HandleChanged;
				document.TextChanged -= HandleTextChanged;
			}

			document = next;

			if (document is not null)
			{
				document.UpdateStarted += HandleUpdateStarted;
				document.UpdateFinished += HandleUpdateFinished;
				document.Changed += HandleChanged;
				document.TextChanged += HandleTextChanged;
			}
		}

		// The requests carry the fixed id and the ranges address one document, so a replacement document retires the wiring.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.Caret.PositionChanged -= HandleCaretMoved;
			textArea.DocumentChanged -= HandleDocumentChanged;

			Attach(null);

			textArea.TextView.BackgroundRenderers.Remove(renderer);
			textArea.TextView.InvalidateLayer(renderer.Layer);
		}

		var hooks = new LinkedEditingControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,
			GetCaretOffset = () => textArea.Caret.Offset,
			ApplyEdits = edits => Apply(editor, edits),
			ShowRanges = ranges => renderer.SetHighlights([.. ranges.Select(range => new DocumentHighlight(range, DocumentHighlightKind.Text))]),
			Detach = Detach,
		};

		textArea.TextView.BackgroundRenderers.Add(renderer);

		textArea.Caret.PositionChanged += HandleCaretMoved;
		textArea.DocumentChanged += HandleDocumentChanged;

		Attach(textArea.Document);

		try
		{
			controller = new LinkedEditingController(documentUri, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			throw;
		}

		return controller;
	}

	// The edits are one batch against the text after the change of the user, so a batch that overlaps itself is rejected whole.
	private static void Apply(TextEditor editor, IReadOnlyList<TextIncrementalEdit> edits)
	{
		TextDocument document = editor.Document ?? throw new InvalidOperationException("The editor has no document assigned.");
		TextEditPreparationResult prepared = TextEditKernel.Prepare(new TextDocumentSnapshot(document), edits);

		if (!prepared.Succeeded)
			throw new InvalidOperationException("The linked edits overlap or leave the text.");

		editor.GetCodeEditor().EditTarget.Apply(prepared.Edits);
	}
}

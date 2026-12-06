using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineCompletions;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.InlineCompletions;

#endif // AVALONIA

/// <summary>
/// Creates an <see cref="InlineCompletionController"/> that draws the suggestion of a provider as faded text
/// after the caret of a text area.
/// </summary>
/// <remarks>
/// The controller reads the text and the caret of the text area and runs on the text area's dispatcher,
/// so it must be created on the text area's thread.
/// </remarks>
public static class InlineCompletionControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for a suggestion after typing pauses,
	/// and draws the answer as faded text after the caret of <paramref name="textArea"/>.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose text and caret the controller asks about and whose text view draws the suggestion.
	/// </param>
	/// <param name="documentUri">
	/// The document whose suggestions the controller shows: the URI that each request carries.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="configureGenerator">
	/// Configures the generator, for example its style, before the first request,
	/// or <see langword="null"/> to keep its defaults. A host keeps the generator to read the suggestion on show
	/// with <see cref="InlineCompletionGenerator.Ghost"/>. The callback runs exactly once, synchronously, before
	/// <c>Create</c> returns.
	/// </param>
	/// <param name="handleKeys">
	/// Whether the text area binds the keys of the suggestion, or <see langword="false"/> for a host that routes
	/// its keys through its own commands and calls the controller's members.
	/// </param>
	/// <param name="isPopupOpen">
	/// Tells whether a popup that takes the same keys is open,
	/// such as a completion popup, or <see langword="null"/> when none is. The keys leave the suggestion alone
	/// while it returns <see langword="true"/>, so the popup takes Tab and Escape first.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>
	/// The controller, which the caller disposes; disposal removes the generator from the text view
	/// and the key handler.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// With <paramref name="handleKeys"/> set,
	/// Tab accepts the whole suggestion, Ctrl+Right accepts its next word, Alt+]
	/// and Alt+[ show the next and the previous one, and Escape dismisses it. Each key acts only while a suggestion
	/// is on show, no selection exists and no modal input handler is active and <paramref name="isPopupOpen"/>
	/// does not report a popup, so an open completion popup takes Tab first and Tab indents as usual otherwise.
	/// </para>
	/// <para>
	/// When the text area replaces its document, the controller removes the suggestion and asks and shows nothing more,
	/// so a host recreates it, as <see cref="InlineCompletionController.HandleDocumentReplaced"/> says.
	/// </para>
	/// </remarks>
	public static InlineCompletionController Create(
		TextArea textArea,
		DocumentUri documentUri,
		IInlineCompletionProvider provider,
		Action<InlineCompletionGenerator>? configureGenerator = null,
		bool handleKeys = true,
		Func<bool>? isPopupOpen = null,
		InlineCompletionControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		TextView textView = textArea.TextView;
		var generator = new InlineCompletionGenerator(textView);

		configureGenerator?.Invoke(generator);

		InlineCompletionController? controller = null;
		TextDocument? document = null;

		void HandleDocumentTextChanged(object? sender, DocumentChangeEventArgs e) =>
			controller?.HandleTextChanged(new TextIncrementalEdit(new TextRange(e.Offset, e.RemovalLength), e.InsertedText.Text));

		// The caret of a typed character moves before or after the edit is reported, so the move is judged on a later turn.
		void HandleCaretPositionChanged(object? sender, EventArgs e) => dispatcher.Post(() => controller?.HandleCaretMoved());

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.Changed -= HandleDocumentTextChanged;

			document = next;

			if (document is not null)
				document.Changed += HandleDocumentTextChanged;
		}

		// The requests carry the fixed id, so a replacement document retires the wiring.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

#if AVALONIA
		void HandleKeyDown(object? sender, KeyEventArgs e)
		{
			e.Handled |=
				controller is not null
				&& HandleKey(
					controller,
					textArea,
					isPopupOpen,
					key: e.Key,
					isControl: e.KeyModifiers == KeyModifiers.Control,
					isAlt: e.KeyModifiers == KeyModifiers.Alt,
					isPlain: e.KeyModifiers == KeyModifiers.None
				);
		}
#else
		void HandleKeyDown(object? sender, KeyEventArgs e)
		{
			e.Handled |=
				controller is not null
				&& HandleKey(
					controller,
					textArea,
					isPopupOpen,
					key: e.Key == Key.System ? e.SystemKey : e.Key,
					isControl: Keyboard.Modifiers == ModifierKeys.Control,
					isAlt: Keyboard.Modifiers == ModifierKeys.Alt,
					isPlain: Keyboard.Modifiers == ModifierKeys.None
				);
		}
#endif // AVALONIA

		void Detach()
		{
			textArea.DocumentChanged -= HandleDocumentChanged;
			textArea.Caret.PositionChanged -= HandleCaretPositionChanged;

			if (handleKeys)
			{
#if AVALONIA
				textArea.RemoveHandler(InputElement.KeyDownEvent, (EventHandler<KeyEventArgs>)HandleKeyDown);
#else
				textArea.PreviewKeyDown -= HandleKeyDown;
#endif
			}

			Attach(null);

			textView.ElementGenerators.Remove(generator);
			textView.LineTransformers.Remove(generator);

			textView.Redraw();
		}

		var hooks = new InlineCompletionControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,
			GetCaretOffset = () => textArea.Caret.Offset,
			ShowGhost = generator.SetGhost,
			ReplaceText = (range, text) => Replace(textArea, offset: range.Offset, length: range.Length, text),
			Detach = Detach,
		};

		textView.ElementGenerators.Add(generator);
		textView.LineTransformers.Add(generator);

		textArea.Caret.PositionChanged += HandleCaretPositionChanged;
		textArea.DocumentChanged += HandleDocumentChanged;

		if (handleKeys)
		{
#if AVALONIA
			textArea.AddHandler(InputElement.KeyDownEvent, (EventHandler<KeyEventArgs>)HandleKeyDown, RoutingStrategies.Tunnel);
#else
			// An instance handler runs after the class handlers of the text area, which hand the key to a stacked input handler such as a completion popup.
			textArea.PreviewKeyDown += HandleKeyDown;
#endif
		}

		Attach(textArea.Document);

		try
		{
			controller = new InlineCompletionController(documentUri, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			throw;
		}

		return controller;
	}

	// Replaces the range in one document change and puts the caret after the new text.
	private static void Replace(TextArea textArea, int offset, int length, string text)
	{
		if (textArea.Document is not { } document)
			return;

		using (document.RunUpdate())
			document.Replace(offset, length, text);

		textArea.Caret.Offset = offset + text.Length;
	}

	private static bool HandleKey(
		InlineCompletionController controller,
		TextArea textArea,
		Func<bool>? isPopupOpen,
		Key key,
		bool isControl,
		bool isAlt,
		bool isPlain
	)
	{
		// A selection or a modal input handler, such as a completion popup or a snippet session, owns these keys.
		if (
			isPopupOpen?.Invoke() == true
			|| !textArea.Selection.IsEmpty
			|| !ReferenceEquals(textArea.ActiveInputHandler, textArea.DefaultInputHandler)
			|| controller.Current is null
		)
		{
			return false;
		}

		return key switch
		{
			Key.Tab when isPlain => controller.Accept(),
			Key.Right when isControl => controller.AcceptNextWord(),
			Key.OemCloseBrackets when isAlt => controller.ShowNext(),
			Key.OemOpenBrackets when isAlt => controller.ShowPrevious(),
			Key.Escape when isPlain => controller.Dismiss(),
			_ => false,
		};
	}
}

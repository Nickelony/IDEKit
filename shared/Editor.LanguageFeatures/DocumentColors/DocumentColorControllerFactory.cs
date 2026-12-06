using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="DocumentColorController"/> that draws a swatch in front of each color of an editor's document.
/// </summary>
/// <remarks>
/// The controller reads the text of the editor and runs on the editor's dispatcher, so it must be created
/// on the editor's thread.
/// </remarks>
public static class DocumentColorControllerFactory
{
	/// <summary>
	/// Creates a controller that draws a swatch before each color of the document that <paramref name="editor"/> shows.
	/// </summary>
	/// <param name="editor">
	/// The editor whose text the controller asks about and whose text view draws the swatches.
	/// </param>
	/// <param name="documentUri">
	/// The document whose colors the controller shows: the URI that each request carries.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also presents a color when it implements
	/// <see cref="IColorPresentationProvider"/> and <paramref name="options"/> name no other presenter.
	/// </param>
	/// <param name="configureGenerator">
	/// Configures the generator, for example to subscribe to <see cref="DocumentColorGenerator.ColorActivated"/>,
	/// before the controller asks for the first colors, or <see langword="null"/> to keep its defaults. A host keeps
	/// the generator to read the colors on show with <see cref="DocumentColorGenerator.Colors"/>.
	/// The callback runs exactly once, synchronously, before <c>Create</c> returns.
	/// </param>
	/// <param name="options">
	/// The controller options, or <see langword="null"/> to use the defaults; a host with a separate presenter
	/// sets <see cref="DocumentColorControllerOptions.PresentationProvider"/>.
	/// </param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the generator from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	/// <remarks>
	/// The controller asks <paramref name="provider"/>
	/// for the colors, and it writes a chosen presentation into the document as one undo step.
	/// When the editor replaces its document, the controller removes the swatches and then neither asks
	/// nor shows anything, so a host recreates it, as <see cref="DocumentColorController.HandleDocumentReplaced"/> says.
	/// </remarks>
	public static DocumentColorController Create(
		TextEditor editor,
		DocumentUri documentUri,
		IDocumentColorProvider provider,
		Action<DocumentColorGenerator>? configureGenerator = null,
		DocumentColorControllerOptions? options = null,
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

		TextView textView = textArea.TextView;
		var generator = new DocumentColorGenerator(textView);

		configureGenerator?.Invoke(generator);

		DocumentColorController? controller = null;
		TextDocument? document = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= HandleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += HandleTextChanged;
		}

		// The requests carry the fixed id and the generator anchors swatches in its own document, so a replacement document retires the wiring.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.DocumentChanged -= HandleDocumentChanged;

			Attach(null);

			textView.ElementGenerators.Remove(generator);
			textView.Redraw();
		}

		var hooks = new DocumentColorControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,
			ShowColors = generator.SetColors,
			ApplyEdits = edits => Apply(editor, edits),
			Detach = Detach,
		};

		textView.ElementGenerators.Add(generator);
		textArea.DocumentChanged += HandleDocumentChanged;

		Attach(textArea.Document);

		try
		{
			controller = new DocumentColorController(documentUri, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			throw;
		}

		return controller;
	}

	// The edits of one presentation are one batch against the text of the request, so a batch that overlaps itself is rejected whole.
	private static void Apply(TextEditor editor, IReadOnlyList<TextIncrementalEdit> edits)
	{
		TextDocument document = editor.Document ?? throw new InvalidOperationException("The editor has no document assigned.");
		TextEditPreparationResult prepared = TextEditKernel.Prepare(new TextDocumentSnapshot(document), edits);

		if (!prepared.Succeeded)
			throw new InvalidOperationException("The edits of the color presentation overlap or leave the text.");

		editor.GetCodeEditor().EditTarget.Apply(prepared.Edits);
	}
}

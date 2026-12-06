using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="CodeLensController"/> that draws the lenses of a text area above their lines and runs
/// one on a click.
/// </summary>
/// <remarks>
/// The controller reads the text of the text area and runs on the text area's dispatcher, so it must be created
/// on the text area's thread.
/// </remarks>
public static partial class CodeLensControllerFactory
{
	/// <summary>
	/// The number of lines above and below the shown lines whose lenses the controller resolves, so a short scroll
	/// finds its lenses already resolved.
	/// </summary>
	public static int DefaultOverscanLines { get; } = 30;

	[LoggerMessage(EventId = 1133, EventName = "CodeLensRunFailed", Level = LogLevel.Warning, Message = "Running the command of a code lens failed.")]
	private static partial void LogRunFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1134,
		EventName = "CodeLensCommandNotRun",
		Level = LogLevel.Warning,
		Message = "The command of the code lens '{Title}' did not run: the lens has no command, or the provider or the host declined it."
	)]
	private static partial void LogCommandNotRun(ILogger logger, string title);

	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for the lenses of <paramref name="textArea"/>,
	/// draws them above the lines of their declarations, and runs the command of a clicked lens.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose text the controller asks about and whose text view draws the lenses.
	/// </param>
	/// <param name="documentUri">
	/// The document whose lenses the controller shows: the URI that each request carries.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also resolves a lens when it implements <see cref="ICodeLensResolver"/>
	/// and asks again when it implements <c>IFeatureRefreshSource</c>.
	/// </param>
	/// <param name="tryRunAsync">
	/// Runs the command of a lens and reports whether it did. What running means is the host's:
	/// <see cref="ICodeActionCommandRunner"/> runs a command that the language server executes, and a host maps
	/// its own commands to its command pipeline.
	/// </param>
	/// <param name="presentation">
	/// The look of the lenses and the callback that reports the lenses on show, or <see langword="null"/> to keep
	/// the defaults.
	/// </param>
	/// <param name="overscanLines">
	/// The number of lines above and below the shown lines whose lenses the controller resolves,
	/// or <see langword="null"/> for <see cref="DefaultOverscanLines"/>.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request, hook and run failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the generator from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/>,
	/// <paramref name="provider"/> or <paramref name="tryRunAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="overscanLines"/> is negative.</exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// A click
	/// on a lens that carries a command runs it. A failure of the run is logged and shown to nobody, and a lens whose command
	/// did not run, because the lens has none or <paramref name="tryRunAsync"/> declined it, is logged too; a cancellation
	/// of the run is ignored. Disposing the controller cancels the token that a running command received.
	/// When the text area replaces its document, the controller removes the lenses and asks
	/// and shows nothing more, so a host recreates it, as <see cref="CodeLensController.HandleDocumentReplaced"/> says.
	/// </remarks>
	public static CodeLensController Create(
		TextArea textArea,
		DocumentUri documentUri,
		ICodeLensProvider provider,
		Func<CodeActionCommand, CancellationToken, Task<bool>> tryRunAsync,
		CodeLensPresentationOptions? presentation = null,
		int? overscanLines = null,
		CodeLensControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(tryRunAsync);

		ArgumentOutOfRangeException.ThrowIfNegative(overscanLines ?? 0);

		int margin = overscanLines ?? DefaultOverscanLines;

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		TextView textView = textArea.TextView;
		var generator = new CodeLensGenerator(textView);

		if (presentation?.Style is { } style)
			generator.Style = style;

		if (presentation is not null)
		{
			generator.FontScale = presentation.FontScale;
			generator.FontFamilySource = presentation.FontFamily;
		}

		CodeLensController? controller = null;
		TextDocument? document = null;

		// Set when the controller detaches, so a click whose run ended because the controller was disposed reports nothing.
		bool isDetached = false;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void HandleVisualLinesChanged(object? sender, EventArgs e) => controller?.HandleViewportChanged();

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= HandleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += HandleTextChanged;
		}

		// The requests carry the fixed id and the generator anchors lenses in its own document, so a replacement document retires the wiring.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		// An async void handler has no caller to receive its exception, so nothing may leave it: a leak reaches the unhandled-exception path of the dispatcher.
		async void HandleLensActivated(object? sender, LensActivatedEventArgs e)
		{
			try
			{
				// An answer of false is the lens without a command, a runner that declined it, or the disposal of the controller.
				if (controller is not null && !await controller.RunAsync(e.Lens).ConfigureAwait(true) && !isDetached && logger is not null)
					LogCommandNotRun(logger, TextTruncator.Truncate(e.Lens.Title ?? string.Empty, TextTruncator.MaxLoggedCharacters));
			}
			catch (OperationCanceledException)
			{
				// The host's runner gave up; that is not a failure to report. The controller returns false when its disposal stopped the command.
			}
			catch (Exception exception)
			{
				if (logger is not null)
					LogRunFailed(logger, exception);
			}
		}

		void Detach()
		{
			isDetached = true;

			textArea.DocumentChanged -= HandleDocumentChanged;
			generator.LensActivated -= HandleLensActivated;
			textView.VisualLinesChanged -= HandleVisualLinesChanged;

			Attach(null);

			textView.ElementGenerators.Remove(generator);
			textView.Redraw();
		}

		var hooks = new CodeLensControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,
			GetVisibleRange = () => ViewportLocator.GetRange(textArea, margin),

			ShowLenses = lenses =>
			{
				generator.SetLenses(lenses);
				presentation?.LensesShown?.Invoke(lenses);
			},

			TryRunAsync = tryRunAsync,
			Detach = Detach,
		};

		textView.ElementGenerators.Add(generator);

		generator.LensActivated += HandleLensActivated;
		textView.VisualLinesChanged += HandleVisualLinesChanged;
		textArea.DocumentChanged += HandleDocumentChanged;

		Attach(textArea.Document);

		try
		{
			controller = new CodeLensController(documentUri, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			throw;
		}

		return controller;
	}
}

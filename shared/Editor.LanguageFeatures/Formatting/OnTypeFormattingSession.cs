using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Formatting;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Formatting;

#endif // AVALONIA

/// <summary>
/// Asks an on-type formatting provider for edits whenever one of its trigger characters is typed,
/// from attachment until disposal.
/// </summary>
/// <remarks>
/// <para>
/// A typed character reaches the session after its input applied,
/// so the request carries the text with the character in it. One request is in flight at a time: a later trigger
/// cancels the earlier one, and disposal cancels the one in flight. An answer to a request whose text the document
/// left behind is dropped by <see cref="FormattingService.FormatOnTypeAsync"/>, and the answer that applies lands
/// as one undo step.
/// </para>
/// <para>
/// The session follows the document the text area showed when it was created, and a typed character after a replacement
/// of the document asks nothing. Every member runs on the editor's thread.
/// </para>
/// </remarks>
internal sealed partial class OnTypeFormattingSession : IDisposable
{
	[LoggerMessage(
		EventId = 1170,
		EventName = "OnTypeFormattingFailed",
		Level = LogLevel.Warning,
		Message = "Formatting after the typed character '{TriggerCharacter}' failed."
	)]
	private static partial void LogFormatFailed(ILogger logger, Exception exception, string triggerCharacter);

	private readonly FormattingService _service;
	private readonly TextEditor _editor;
	private readonly DocumentUri _documentUri;
	private readonly IOnTypeFormattingProvider _provider;
	private readonly Func<FormattingOptions> _optionsFactory;
	private readonly ILogger? _logger;
	private readonly Action<Exception>? _reportFault;
	private readonly TextDocument? _document;
	private readonly TypedTextSession _typedText;

	// The request in flight, or null when none is; a later trigger and the disposal cancel it, and the request disposes its own source when it ends.
	private CancellationTokenSource? _inFlight;
	private bool _isDisposed;

	/// <param name="service">The service that asks the provider and applies the answer.</param>
	/// <param name="editor">The editor whose typed characters trigger the formatting.</param>
	/// <param name="documentUri">The URI of the document that the provider's edits address.</param>
	/// <param name="provider">
	/// The provider that answers the requests and, when it implements the interface, names the trigger characters.
	/// </param>
	/// <param name="optionsFactory">Reads the formatting options each time a request is made.</param>
	/// <param name="logger">The logger a fault is written to when no callback receives it, or <see langword="null"/> to log nothing.</param>
	/// <param name="reportFault">
	/// Receives a fault the session contains, or <see langword="null"/> to log it as a warning through <paramref name="logger"/>.
	/// </param>
	internal OnTypeFormattingSession(
		FormattingService service,
		TextEditor editor,
		DocumentUri documentUri,
		IOnTypeFormattingProvider provider,
		Func<FormattingOptions> optionsFactory,
		ILogger? logger,
		Action<Exception>? reportFault
	)
	{
		_service = service;
		_editor = editor;
		_documentUri = documentUri;
		_provider = provider;
		_optionsFactory = optionsFactory;
		_logger = logger;
		_reportFault = reportFault;
		_document = editor.Document;
		_typedText = new TypedTextSession(editor.TextArea, HandleCharacterTyped);
	}

	/// <summary>Detaches the editor and cancels the request in flight.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_typedText.Dispose();
		Interlocked.Exchange(ref _inFlight, null)?.Cancel();
	}

	private void HandleCharacterTyped(char character, int caretOffset)
	{
		if (_isDisposed || !ReferenceEquals(_editor.Document, _document))
			return;

		string typed = character.ToString();

		if (_provider is not IOnTypeFormattingTriggerCharacters named || !named.TriggerCharacters.Contains(typed, StringComparer.Ordinal))
			return;

		var source = new CancellationTokenSource();

		Interlocked.Exchange(ref _inFlight, source)?.Cancel();

		_ = FormatAsync(typed, source);
	}

	// No caller awaits a request that a keystroke started, so a fault of the provider or of the apply step goes to the host's fault callback,
	// and to the logger when the host supplies no callback.
	private async Task FormatAsync(string triggerCharacter, CancellationTokenSource source)
	{
		try
		{
			await _service
				.FormatOnTypeAsync(
					editor: _editor.GetCodeEditor(),
					provider: _provider,
					documentUri: _documentUri,
					triggerCharacter,
					options: _optionsFactory(),
					cancellationToken: source.Token
				)
				.ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (source.IsCancellationRequested)
		{
			// A later trigger or the disposal canceled the request.
		}
		catch (Exception exception)
		{
			if (_reportFault is not null)
				_reportFault(exception);
			else if (_logger is not null)
				LogFormatFailed(_logger, exception, triggerCharacter);
		}
		finally
		{
			Interlocked.CompareExchange(ref _inFlight, null, source);
			source.Dispose();
		}
	}
}

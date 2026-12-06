using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;

/// <summary>
/// Keeps the inline completion of one editor current: it asks a provider after typing pauses and manages the suggestion
/// on show.
/// </summary>
/// <remarks>
/// <para>
/// The controller asks a provider once the text has stayed unchanged for the debounce delay. It cancels the request in flight at the next edit
/// or caret move.
/// </para>
/// <list type="bullet">
/// <item><description>An answer that arrives after an edit or a caret move is dropped, because its offsets and its caret describe text that is gone.</description></item>
/// <item><description>A suggestion whose replaced text does not start with the text before the caret is left out, and so is one that adds nothing the document does not hold.</description></item>
/// <item><description>An empty answer removes the suggestion on show.</description></item>
/// <item><description>A request that fails keeps the suggestion on show and logs the failure. An answer of <see langword="null"/> keeps it without a log entry.</description></item>
/// </list>
/// <para>
/// An edit that inserts, at the caret, text the suggestion continues with keeps the suggestion and shortens the shown text, so typing along asks nothing.
/// Any other edit and any other caret move removes it, and an edit asks again after the debounce delay.
/// </para>
/// <para>
/// <see cref="Accept"/> and <see cref="AcceptNextWord"/> insert the suggestion through the replace hook, <see cref="ShowNext"/> and <see cref="ShowPrevious"/>
/// step through the answers, and <see cref="Dismiss"/> removes the suggestion.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class InlineCompletionController : IDisposable
{
	[LoggerMessage(
		EventId = 1150,
		EventName = "InlineCompletionRequestFailed",
		Level = LogLevel.Warning,
		Message = "The inline completion request failed."
	)]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1151,
		EventName = "InlineCompletionHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "An inline completion host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentUri _documentUri;
	private readonly IInlineCompletionProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Func<int> _getCaretOffset;
	private readonly Action<InlineCompletionGhost?> _showGhost;
	private readonly Action<TextRange, string> _replaceText;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;
	private bool _isEnabled = true;

	// Set while the controller inserts an accepted suggestion, whose edit must not ask for the next one.
	private bool _isAccepting;

	// The suggestions on offer, in the current coordinates of the text, and the caret that their remaining text follows.
	private List<Suggestion>? _suggestions;

	private int _index;
	private int _caret;

	// The caret of the request in flight, so a caret move to another place drops its answer.
	private int? _requestCaret;

	/// <param name="documentUri">
	/// The document whose suggestions
	/// the controller shows: the URI that each request carries. The controller serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="hooks">The editor callbacks; the hook group documents which members are required.</param>
	/// <param name="dispatcher">The dispatcher whose thread the members, the debounce timer and the hooks run on.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="provider"/>,
	/// <paramref name="hooks"/> or <paramref name="dispatcher"/> is <see langword="null"/>, or a required hook
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public InlineCompletionController(
		DocumentUri documentUri,
		IInlineCompletionProvider provider,
		InlineCompletionControllerHooks hooks,
		IUiDispatcher dispatcher,
		InlineCompletionControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.GetCaretOffset);
		ArgumentNullException.ThrowIfNull(hooks.ShowGhost);
		ArgumentNullException.ThrowIfNull(hooks.ReplaceText);

		// The controller shows its suggestion on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		InlineCompletionControllerOptions resolvedOptions = options ?? InlineCompletionControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_getCaretOffset = hooks.GetCaretOffset;
		_showGhost = hooks.ShowGhost;
		_replaceText = hooks.ReplaceText;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);
	}

	/// <summary>
	/// Whether the controller asks for suggestions and shows them; defaults to <see langword="true"/>.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// Setting it to <see langword="false"/> cancels the request in flight and removes the suggestion on show.
	/// A host binds it to a command, so the user turns suggestions off without losing the controller.
	/// </remarks>
	public bool IsEnabled
	{
		get => _isEnabled;
		set
		{
			if (_lifetime.IsDisposed || _isDocumentReplaced || _isEnabled == value)
				return;

			_dispatcher.VerifyAccess();

			_isEnabled = value;

			if (!value)
				Retire();
		}
	}

	/// <summary>The suggestion on show, or <see langword="null"/> when there is none.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	public InlineCompletionGhost? Current
	{
		get
		{
			_dispatcher.VerifyAccess();
			return GetGhost();
		}
	}

	/// <summary>
	/// Reports an edit of the document, which keeps the suggestion the edit types along or else removes
	/// it and asks again.
	/// </summary>
	/// <param name="change">
	/// The edit the user made: the range it replaced in the text before the edit, whose <see cref="TextRange.Offset"/> is
	/// where the edit starts and whose <see cref="TextRange.Length"/> is the number of characters it removed, and the
	/// text that took its place.
	/// </param>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// An insertion at the caret that the suggestion continues with shortens the shown
	/// text and asks nothing. A suggestion that the insertion completes ends, and any other edit removes the suggestion
	/// and restarts the debounce delay. The request in flight is canceled in every case.
	/// </para>
	/// <para>
	/// A call after disposal or after <see cref="HandleDocumentReplaced"/> does nothing.
	/// </para>
	/// </remarks>
	public void HandleTextChanged(TextIncrementalEdit change)
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		// The request in flight asked about text that is gone, so it is canceled and its answer is dropped.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();
		_requestCaret = null;

		// A default edit holds no text, which reads as an edit that inserted nothing.
		if (change.Range.Length == 0 && change.Range.Offset == _caret && TryContinue(change.NewText ?? string.Empty))
		{
			_debouncer.Cancel();
			return;
		}

		Clear();

		if (_isEnabled && !_isAccepting)
			_debouncer.Arm(() => _ = RequestAsync(InlineCompletionTriggerKind.Automatic));
		else
			_debouncer.Cancel();
	}

	/// <summary>
	/// Reports that the caret moved, which removes a suggestion that does not follow the caret and drops an answer
	/// for another place.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// A host calls it on a later dispatcher turn than the edit that moved the caret, so the caret of a typed character
	/// and its edit are both known by then. A call after disposal or after <see cref="HandleDocumentReplaced"/>
	/// does nothing.
	/// </para>
	/// </remarks>
	public void HandleCaretMoved()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		if (!CallbackContainment.TryRun(_getCaretOffset, ReportHostCallbackFault, out int caret))
			return;

		if (_suggestions is not null && caret != _caret)
			Clear();

		if (_requestCaret is { } requestCaret && requestCaret != caret)
		{
			_lifetime.CancelAndInvalidate();
			_lifetime.AdvanceGeneration();
			_requestCaret = null;
		}
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller removes the suggestion, cancels the request in flight
	/// and the scheduled one, and asks and shows nothing more. A call after disposal or a second call does nothing.
	/// </remarks>
	public void HandleDocumentReplaced()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		_isDocumentReplaced = true;

		Retire();
	}

	/// <summary>Asks for a suggestion at the caret now, without waiting for the debounce delay.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The request carries <see cref="InlineCompletionTriggerKind.Invoked"/>.
	/// The call does nothing while the controller
	/// is turned off, after disposal and after <see cref="HandleDocumentReplaced"/>.
	/// </remarks>
	public void Trigger()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
			return;

		_dispatcher.VerifyAccess();

		_debouncer.Cancel();
		_ = RequestAsync(InlineCompletionTriggerKind.Invoked);
	}

	/// <summary>Inserts the suggestion on show, replacing the text its range covers, as one edit.</summary>
	/// <returns>
	/// <see langword="true"/> when a suggestion was on show and is inserted; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The edit asks for no new suggestion, so the next one follows the next edit the user makes.
	/// </remarks>
	public bool Accept()
	{
		if (!TryGetCurrent(out Suggestion? suggestion, out string remainder))
			return false;

		Clear();
		Insert(TextRange.FromBounds(_caret, suggestion.End), remainder);

		return true;
	}

	/// <summary>Inserts the next word of the suggestion on show and keeps the rest of it on show.</summary>
	/// <returns>
	/// <see langword="true"/> when a suggestion was on show and a word
	/// of it is inserted; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// A word is the whitespace in front of a run of letters, digits and underscores, or in front of a run
	/// of other characters. The text that the range of the suggestion covers after the caret stays until the whole
	/// suggestion is accepted. Accepting the last word accepts the suggestion.
	/// </remarks>
	public bool AcceptNextWord()
	{
		if (!TryGetCurrent(out Suggestion? suggestion, out _))
			return false;

		string shown = GetShown(suggestion, _caret);
		int length = NextWordLength(shown);

		if (length >= shown.Length)
			return Accept();

		// The host reports the insertion as an edit at the caret, which the suggestion continues with, so the rest stays on show.
		Insert(new TextRange(_caret, 0), shown[..length]);

		return true;
	}

	/// <summary>Shows the next of the suggestions on offer, after the last one the first.</summary>
	/// <returns><see langword="true"/> when a suggestion was on show; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	public bool ShowNext() => Step(1);

	/// <summary>Shows the previous of the suggestions on offer, before the first one the last.</summary>
	/// <returns><see langword="true"/> when a suggestion was on show; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	public bool ShowPrevious() => Step(-1);

	/// <summary>Removes the suggestion on show and cancels the request in flight and the scheduled one.</summary>
	/// <returns><see langword="true"/> when a suggestion was on show; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The controller asks again after the next edit that the user makes.
	/// </remarks>
	public bool Dismiss()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return false;

		_dispatcher.VerifyAccess();

		bool hadSuggestion = _suggestions is not null;

		Retire();

		return hadSuggestion;
	}

	/// <summary>
	/// Cancels the request in flight
	/// and the scheduled one, and calls <see cref="InlineCompletionControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="InlineCompletionControllerHooks.Detach"/> runs after disposal, and the method
	/// is idempotent.
	/// </remarks>
	public void Dispose()
	{
		if (_lifetime.IsDisposed)
			return;

		_lifetime.Dispose();
		_debouncer.Dispose();

		if (_detach is { } detach)
			CallbackContainment.TryRun(detach, ReportHostCallbackFault);
	}

	// The length of the first word of a text: its leading whitespace and then a run of word characters, or a run of other characters.
	private static int NextWordLength(string text)
	{
		int index = 0;

		while (index < text.Length && char.IsWhiteSpace(text[index]))
			index++;

		if (index == text.Length)
			return index;

		bool isWord = IsWordCharacter(text[index]);

		while (index < text.Length && !char.IsWhiteSpace(text[index]) && IsWordCharacter(text[index]) == isWord)
			index++;

		return index;
	}

	private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

	private static string GetRemainder(Suggestion suggestion, int caret) => suggestion.InsertText[(caret - suggestion.Start)..];

	// The part of the remainder that the document does not hold: when the suggestion ends with the text after the caret that it replaces, that end
	// stands in the document already, so drawing it would show it twice.
	private static string GetShown(Suggestion suggestion, int caret)
	{
		string remainder = GetRemainder(suggestion, caret);

		return suggestion.Tail.Length > 0 && remainder.EndsWith(suggestion.Tail, StringComparison.Ordinal)
			? remainder[..^suggestion.Tail.Length]
			: remainder;
	}

	private InlineCompletionGhost? GetGhost()
	{
		return _suggestions is { } suggestions
			? new InlineCompletionGhost(Offset: _caret, Text: GetShown(suggestions[_index], _caret), Index: _index, Count: suggestions.Count)
			: null;
	}

	private bool TryGetCurrent([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Suggestion? suggestion, out string remainder)
	{
		suggestion = null;
		remainder = string.Empty;

		if (_lifetime.IsDisposed || _isDocumentReplaced || _suggestions is null)
			return false;

		_dispatcher.VerifyAccess();

		// A host that did not report a caret move leaves a suggestion for a place the caret has left.
		if (!CallbackContainment.TryRun(_getCaretOffset, ReportHostCallbackFault, out int caret) || caret != _caret)
		{
			Clear();
			return false;
		}

		suggestion = _suggestions[_index];
		remainder = GetRemainder(suggestion, _caret);

		return true;
	}

	private bool Step(int direction)
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || _suggestions is not { } suggestions)
			return false;

		_dispatcher.VerifyAccess();

		_index = (_index + direction + suggestions.Count) % suggestions.Count;
		ShowCurrent();

		return true;
	}

	// An insertion at the caret keeps the suggestions whose remaining text starts with it, and moves the caret and the ends of their ranges along.
	private bool TryContinue(string insertedText)
	{
		if (_suggestions is not { } suggestions || insertedText.Length == 0)
			return false;

		Suggestion current = suggestions[_index];
		var kept = new List<Suggestion>(suggestions.Count);

		foreach (Suggestion suggestion in suggestions)
		{
			string shown = GetShown(suggestion, _caret);

			if (shown.Length > insertedText.Length && shown.StartsWith(insertedText, StringComparison.Ordinal))
				kept.Add(suggestion with { End = suggestion.End + insertedText.Length });
		}

		if (kept.Count == 0)
			return false;

		int index = kept.FindIndex(suggestion => suggestion.InsertText == current.InsertText && suggestion.Start == current.Start);

		_suggestions = kept;
		_index = Math.Max(index, 0);
		_caret += insertedText.Length;

		ShowCurrent();

		return true;
	}

	private void Insert(TextRange range, string text)
	{
		bool wasAccepting = _isAccepting;

		_isAccepting = true;

		try
		{
			CallbackContainment.TryRun(() => _replaceText(range, text), ReportHostCallbackFault);
		}
		finally
		{
			_isAccepting = wasAccepting;
		}
	}

	// Removes the suggestion, the request in flight and the scheduled one, which an edit or a caret move after this call starts anew.
	private void Retire()
	{
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();
		_debouncer.Cancel();
		_requestCaret = null;

		Clear();
	}

	private async Task RequestAsync(InlineCompletionTriggerKind triggerKind)
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
			return;

		// The request supersedes the outstanding one before it reads the text, and its generation is taken before the read, so an edit that
		// lands from here on makes this request stale.
		_lifetime.CancelAndInvalidate();
		int generation = _lifetime.AdvanceGeneration();

		if (!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text) || text is null)
			return;

		if (!CallbackContainment.TryRun(_getCaretOffset, ReportHostCallbackFault, out int caret))
			return;

		caret = Math.Clamp(caret, 0, text.Length);
		_requestCaret = caret;

		bool failureReported = false;

		try
		{
			// The provider's continuation can resume on any thread, so the currency check and the show are one step on the dispatcher.
			await _lifetime
				.RunAsync(
					state: new InlineCompletionRequest(documentUri: _documentUri, documentText: text, caretOffset: caret, triggerKind),
					computeAsync: _provider.GetInlineCompletionsAsync,

					apply: items =>
						_dispatcher.Invoke(() =>
						{
							// A provider that has no answer returns null, so the suggestion on show stays.
							if (items is null || !_lifetime.IsCurrent(generation))
								return;

							_requestCaret = null;
							Adopt(text, caret, items);
						}),

					onFailure: exception =>
					{
						failureReported = true;
						LogRequestFailed(_logger, exception);
					}
				)
				.ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			// An edit, a newer request or disposal canceled the request; whatever canceled it owns the suggestion on show.
		}
		catch (Exception exception)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
	}

	private void Adopt(string text, int caret, IReadOnlyList<InlineCompletionItem> items)
	{
		var suggestions = new List<Suggestion>(items.Count);

		foreach (InlineCompletionItem item in items)
		{
			TextRange range = item.Range ?? new TextRange(caret, 0);
			int typedLength = caret - range.Offset;

			// A snippet is inserted as the text of its default values; the faded text cannot step through its tab stops.
			string insertText = item.IsSnippet ? SnippetExpander.Default.Expand(item.InsertText).Text : item.InsertText;

			// The text before the caret is shown already, so the suggestion must continue it; anything else is not a suggestion for this caret.
			if (
				range.Offset > caret
				|| range.EndOffset < caret
				|| range.EndOffset > text.Length
				|| insertText.Length <= typedLength
				|| string.CompareOrdinal(strA: text, indexA: range.Offset, strB: insertText, indexB: 0, length: typedLength) != 0
			)
			{
				continue;
			}

			var suggestion = new Suggestion(insertText, Start: range.Offset, End: range.EndOffset, Tail: text[caret..range.EndOffset]);

			// A suggestion that adds nothing the document does not hold has nothing to show.
			if (GetShown(suggestion, caret).Length > 0)
				suggestions.Add(suggestion);
		}

		if (suggestions.Count == 0)
		{
			Clear();
			return;
		}

		_suggestions = suggestions;
		_index = 0;
		_caret = caret;

		ShowCurrent();
	}

	private void ShowCurrent() => Show(GetGhost());

	private void Clear()
	{
		if (_suggestions is null)
			return;

		_suggestions = null;
		Show(null);
	}

	private void Show(InlineCompletionGhost? ghost) => CallbackContainment.TryRun(() => _showGhost(ghost), ReportHostCallbackFault);

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);

	/// <summary>One suggestion in the current coordinates of the text.</summary>
	/// <param name="InsertText">The text that replaces the range.</param>
	/// <param name="Start">The start of the replaced range, which is not after the caret.</param>
	/// <param name="End">The end of the replaced range, which is not before the caret.</param>
	/// <param name="Tail">
	/// The text from the caret to the end of the replaced range, which stays in the document until the suggestion
	/// is accepted.
	/// </param>
	private sealed record Suggestion(string InsertText, int Start, int End, string Tail);
}

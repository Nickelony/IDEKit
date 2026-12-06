using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing;

/// <summary>
/// Keeps the ranges that change together with the caret current, and writes an edit
/// of one of them into the others as it is typed.
/// </summary>
/// <remarks>
/// <para>
/// The controller asks for the ranges at the caret once the caret rests, and holds them while the caret stays inside one of them.
/// </para>
/// <list type="bullet">
/// <item><description>An edit inside one range is written into every other range through <see cref="LinkedEditingControllerHooks.ApplyEdits"/>, so the ranges keep one content.</description></item>
/// <item><description>An edit that leaves content which does not match the word pattern, an edit that overlaps a range partly, and a change that the host cannot describe end the linking. The document keeps what the user typed, and the controller then asks again where the caret rests.</description></item>
/// <item><description>An answer that arrives after a move or an edit is dropped.</description></item>
/// <item><description>A request that fails ends the linking and logs the failure. An answer of <see langword="null"/>, one with fewer than two ranges, overlapping ranges, or no range at the caret ends it without a log entry.</description></item>
/// </list>
/// <para>
/// <see cref="IsEnabled"/> turns the linking off and on.
/// </para>
/// <para>
/// <include file="../../../../../shared/docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// </remarks>
public sealed partial class LinkedEditingController : IDisposable
{
	[LoggerMessage(
		EventId = 1154,
		EventName = "LinkedEditingRequestFailed",
		Level = LogLevel.Warning,
		Message = "The linked editing request failed."
	)]
	private static partial void LogRequestFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1155,
		EventName = "LinkedEditingHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A linked editing host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private static readonly TimeSpan s_patternTimeout = TimeSpan.FromMilliseconds(100.0);

	private readonly DocumentUri _documentUri;
	private readonly ILinkedEditingRangeProvider _provider;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<string> _getText;
	private readonly Func<int> _getCaretOffset;
	private readonly Action<IReadOnlyList<TextIncrementalEdit>> _applyEdits;
	private readonly Action<IReadOnlyList<TextRange>>? _showRanges;
	private readonly Action? _detach;
	private readonly ILogger _logger;
	private readonly Regex _defaultPattern;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// The linked set the caret rests in, which an edit inside one of its ranges writes into the others.
	private LinkedSet? _linked;

	// Set while the host applies the edits of a linked edit, so the change events of those edits are not read as the user's.
	private bool _isApplying;

	// Set once the editor replaced its document: a request must never carry another document's text under the fixed id.
	private bool _isDocumentReplaced;
	private bool _isEnabled = true;

	/// <param name="documentUri">
	/// The document
	/// whose ranges the controller links: the URI that each request carries. The controller serves that one document,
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
	public LinkedEditingController(
		DocumentUri documentUri,
		ILinkedEditingRangeProvider provider,
		LinkedEditingControllerHooks hooks,
		IUiDispatcher dispatcher,
		LinkedEditingControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.GetCaretOffset);
		ArgumentNullException.ThrowIfNull(hooks.ApplyEdits);

		// The controller writes into the document on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		LinkedEditingControllerOptions resolvedOptions = options ?? LinkedEditingControllerOptions.Default;

		_documentUri = documentUri;
		_provider = provider;
		_dispatcher = dispatcher;
		_getText = hooks.GetText;
		_getCaretOffset = hooks.GetCaretOffset;
		_applyEdits = hooks.ApplyEdits;
		_showRanges = hooks.ShowRanges;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;

		_defaultPattern =
			CreatePattern(resolvedOptions.DefaultWordPattern)
			?? throw new ArgumentException("The word pattern is not a valid regular expression.", nameof(options));

		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);

		dispatcher.Post(() => _ = RequestAsync());
	}

	/// <summary>
	/// Whether the controller links ranges and writes edits into them; defaults to <see langword="true"/>.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// Setting it to <see langword="false"/> cancels the request in flight and ends the linking, so a typed edit stays
	/// in its own range. Setting it to <see langword="true"/> asks at the caret at once. A host binds it to a command,
	/// so the user turns the linking off without losing the controller.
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

			_lifetime.CancelAndInvalidate();
			_lifetime.AdvanceGeneration();
			_debouncer.Cancel();

			if (value)
				_ = RequestAsync();
			else
				SetLinked(null);
		}
	}

	/// <summary>
	/// The ranges that an edit of one of them is written into now, or an empty list while nothing is linked.
	/// </summary>
	/// <remarks>
	/// The ranges address the current text of the document and move with the edits that the controller writes.
	/// </remarks>
	public IReadOnlyList<TextRange> LinkedRanges => _linked?.Ranges ?? [];

	/// <summary>
	/// Reports a move of the caret, which drops the answer in flight and, when the caret left the linked ranges,
	/// ends the linking.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// A caret that stays inside a linked range, or on its boundary, keeps the linking. Otherwise, the controller asks
	/// again once the caret rests. A call while the controller writes a linked edit,
	/// after disposal or after <see cref="HandleDocumentReplaced"/> does nothing.
	/// </para>
	/// <para>
	/// A host reports a caret move that an edit caused after <see cref="HandleTextChanged(TextIncrementalEdit)"/> of that
	/// edit, so the controller compares the caret with ranges that already follow the edit. A binding that batches edits
	/// in an update holds the move until the update ends, because the controller cannot defer the move itself: it has no
	/// view of the engine's update and undo grouping.
	/// </para>
	/// </remarks>
	public void HandleCaretMoved()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || _isApplying)
			return;

		_dispatcher.VerifyAccess();

		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		if (!_isEnabled)
			return;

		if (
			_linked is { } linked
			&& CallbackContainment.TryRun(_getCaretOffset, ReportHostCallbackFault, out int caret)
			&& IsInsideARange(linked.Ranges, caret)
		)
		{
			_debouncer.Cancel();
			return;
		}

		SetLinked(null);
		_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports a change of the document that the host cannot describe, which ends the linking and asks
	/// again where the caret rests.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// A call while the controller writes a linked edit, after disposal or after <see cref="HandleDocumentReplaced"/>
	/// does nothing.
	/// </remarks>
	public void HandleTextChanged()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || _isApplying)
			return;

		_dispatcher.VerifyAccess();

		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		SetLinked(null);

		if (_isEnabled)
			_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports one edit of the document, which writes it into the other linked ranges when it lies inside one of them.
	/// </summary>
	/// <param name="change">
	/// The edit the user made: the range it replaced in the text before the edit, and the text that took its place.
	/// </param>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// An edit inside one range gives that range new content, and the controller replaces the content
	/// of every other range with it, as one batch for <see cref="LinkedEditingControllerHooks.ApplyEdits"/>.
	/// An edit between the ranges moves the ranges behind it. An edit that overlaps a range partly, or that leaves
	/// content which does not match the word pattern, ends the linking. A call while the controller writes
	/// a linked edit, while linking is off, after disposal or after <see cref="HandleDocumentReplaced"/> does nothing.
	/// </para>
	/// <para>
	/// Without linked ranges, the edit asks again where the caret rests, like <see cref="HandleTextChanged()"/>.
	/// </para>
	/// </remarks>
	public void HandleTextChanged(TextIncrementalEdit change)
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || _isApplying)
			return;

		_dispatcher.VerifyAccess();

		// The request in flight asked about text that is gone, so it is canceled and its answer is dropped.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		if (!_isEnabled)
			return;

		if (_linked is not { } linked)
		{
			_debouncer.Arm(() => _ = RequestAsync());
			return;
		}

		if (TryLink(linked, change))
			return;

		SetLinked(null);
		_debouncer.Arm(() => _ = RequestAsync());
	}

	/// <summary>
	/// Reports that the editor shows another document, which retires the controller until it is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the controller's dispatcher thread.</exception>
	/// <remarks>
	/// The id of a controller is fixed, so the controller ends the linking, cancels the request in flight
	/// and the scheduled one, and asks and writes nothing more. A call after disposal or a second call does nothing.
	/// </remarks>
	public void HandleDocumentReplaced()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced)
			return;

		_dispatcher.VerifyAccess();

		_isDocumentReplaced = true;
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();
		_debouncer.Cancel();

		SetLinked(null);
	}

	/// <summary>
	/// Cancels the request in flight
	/// and the scheduled one, and calls <see cref="LinkedEditingControllerHooks.Detach"/>.
	/// </summary>
	/// <remarks>
	/// No hook other than <see cref="LinkedEditingControllerHooks.Detach"/> runs after disposal, and the method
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

	private static Regex? CreatePattern(string? pattern)
	{
		if (string.IsNullOrWhiteSpace(pattern))
			return null;

		try
		{
			return new Regex($@"\A(?:{pattern})\z", RegexOptions.CultureInvariant, s_patternTimeout);
		}
		catch (ArgumentException)
		{
			return null;
		}
	}

	private static bool IsInsideARange(IReadOnlyList<TextRange> ranges, int offset) =>
		ranges.Any(range => range.Offset <= offset && offset <= range.EndOffset);

	private static bool Matches(Regex pattern, string content)
	{
		try
		{
			return pattern.IsMatch(content);
		}
		catch (RegexMatchTimeoutException)
		{
			return false;
		}
	}

	// Returns false when the linking ends, and true when the set stays, with its ranges moved to the text after the edit.
	private bool TryLink(LinkedSet linked, TextIncrementalEdit change)
	{
		if (!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text) || text is null)
			return false;

		TextRange[] ranges = linked.Ranges;

		int delta = change.NewText.Length - change.Range.Length;
		int sourceIndex = Array.FindIndex(ranges, range => range.Offset <= change.Range.Offset && change.Range.EndOffset <= range.EndOffset);

		if (sourceIndex < 0)
			return MoveBehind(linked, change, delta, textLength: text.Length);

		// The ranges in the text after the user's edit: the edited range has its new length, and the ranges behind it have moved.
		var after = new TextRange[ranges.Length];

		for (int index = 0; index < ranges.Length; index++)
		{
			TextRange range = ranges[index];

			after[index] =
				index < sourceIndex ? range
				: index == sourceIndex ? new TextRange(range.Offset, range.Length + delta)
				: new TextRange(range.Offset + delta, range.Length);
		}

		TextRange source = after[sourceIndex];

		if (!source.FitsWithin(text.Length))
			return false;

		string content = source.GetText(text);

		if (!Matches(linked.Pattern, content))
			return false;

		if (!TryPlanEdits(ranges: after, sourceIndex, content, text, out List<TextIncrementalEdit> edits))
			return false;

		if (edits.Count > 0 && !Apply(edits))
			return false;

		var updated = new TextRange[ranges.Length];
		int shift = 0;

		for (int index = 0; index < after.Length; index++)
		{
			int length = index == sourceIndex ? after[index].Length : content.Length;

			updated[index] = new TextRange(after[index].Offset + shift, length);
			shift += length - after[index].Length;
		}

		SetLinked(linked with { Ranges = updated });

		return true;
	}

	// An edit between the ranges keeps the linking and moves the ranges behind it, and an edit that overlaps a range partly ends it.
	private bool MoveBehind(LinkedSet linked, TextIncrementalEdit change, int delta, int textLength)
	{
		TextRange[] ranges = linked.Ranges;

		if (ranges.Any(range => range.Offset < change.Range.EndOffset && change.Range.Offset < range.EndOffset))
			return false;

		TextRange[] moved =
		[
			.. ranges.Select(range => range.Offset >= change.Range.EndOffset ? new TextRange(range.Offset + delta, range.Length) : range),
		];

		if (moved.Any(range => !range.FitsWithin(textLength)))
			return false;

		SetLinked(linked with { Ranges = moved });

		return true;
	}

	private static bool TryPlanEdits(TextRange[] ranges, int sourceIndex, string content, string text, out List<TextIncrementalEdit> edits)
	{
		edits = [];

		for (int index = 0; index < ranges.Length; index++)
		{
			if (index == sourceIndex)
				continue;

			TextRange target = ranges[index];

			if (!target.FitsWithin(text.Length))
				return false;

			string current = target.GetText(text);

			if (string.Equals(current, content, StringComparison.Ordinal))
				continue;

			TextIncrementalEdit local = TextIncrementalEditCalculator.Compute(current, content);

			edits.Add(new TextIncrementalEdit(new TextRange(target.Offset + local.Range.Offset, local.Range.Length), local.NewText));
		}

		return true;
	}

	private bool Apply(IReadOnlyList<TextIncrementalEdit> edits)
	{
		_isApplying = true;

		try
		{
			return CallbackContainment.TryRun(() => _applyEdits(edits), ReportHostCallbackFault);
		}
		finally
		{
			_isApplying = false;
		}
	}

	private async Task RequestAsync()
	{
		if (_lifetime.IsDisposed || _isDocumentReplaced || !_isEnabled)
			return;

		// The request supersedes the outstanding one before it reads the text, and its generation is taken before the read, so a move or an edit
		// that lands from here on makes this request stale.
		_lifetime.CancelAndInvalidate();
		int generation = _lifetime.AdvanceGeneration();

		if (
			!CallbackContainment.TryRun(_getText, ReportHostCallbackFault, out string? text)
			|| text is null
			|| !CallbackContainment.TryRun(_getCaretOffset, ReportHostCallbackFault, out int caret)
		)
		{
			return;
		}

		bool failureReported = false;
		int clamped = Math.Clamp(caret, 0, text.Length);

		try
		{
			// The provider's continuation can resume on any thread, so the currency check and the link are one step on the dispatcher.
			await _lifetime
				.RunAsync(
					state: new LinkedEditingRangeRequest(_documentUri, text, clamped),
					computeAsync: _provider.GetLinkedEditingRangesAsync,

					apply: answer =>
						_dispatcher.Invoke(() =>
						{
							if (_lifetime.IsCurrent(generation))
								SetLinked(CreateLinkedSet(answer, text.Length, clamped));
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
			// A move, an edit, a newer request or disposal canceled the request; whatever canceled it owns the linked ranges.
		}
		catch (Exception exception)
		{
			if (_lifetime.IsDisposed || failureReported)
				return;

			LogRequestFailed(_logger, exception);
		}
	}

	// A set links when it holds two ranges at least that lie inside the text and do not overlap, and the caret rests in one of them.
	private LinkedSet? CreateLinkedSet(LinkedEditingRanges? answer, int textLength, int caret)
	{
		if (answer is null || answer.Ranges.Count < 2 || answer.Ranges.Any(range => !range.FitsWithin(textLength)))
			return null;

		TextRange[] ranges = [.. answer.Ranges.OrderBy(range => range.Offset)];

		for (int index = 1; index < ranges.Length; index++)
		{
			if (ranges[index].Offset < ranges[index - 1].EndOffset)
				return null;
		}

		if (!IsInsideARange(ranges, caret))
			return null;

		return new LinkedSet(ranges, CreatePattern(answer.WordPattern) ?? _defaultPattern);
	}

	private void SetLinked(LinkedSet? linked)
	{
		if (linked is null && _linked is null)
			return;

		_linked = linked;

		if (_showRanges is { } show)
		{
			IReadOnlyList<TextRange> ranges = linked?.Ranges ?? [];
			CallbackContainment.TryRun(() => show(ranges), ReportHostCallbackFault);
		}
	}

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);

	private sealed record LinkedSet(TextRange[] Ranges, Regex Pattern);
}

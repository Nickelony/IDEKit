using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using TextMateSharp.Grammars;
using TextMateSharp.Model;
#if AVALONIA
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.TextMate.Avalonia;

#else
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.TextMate.Wpf;

#endif // AVALONIA

/// <summary>
/// Provides TextMateSharp with a zero-based view of the editor's <see cref="TextDocument"/> lines,
/// each ended by one line feed whatever terminator the document uses, and tracking the document as it changes.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The view is an incrementally maintained snapshot. Line texts are copied, which duplicates the document
/// text in memory, so the tokenizer can read them from its background thread while the document stays owned
/// by the UI thread.
/// </description>
/// </item>
/// <item>
/// <description>
/// A grammar sees the same text whether the document ends its lines with <c>\n</c>, <c>\r\n</c> or <c>\r</c>,
/// and the last line is ended too, as TextMateSharp does for a line without a terminator.
/// </description>
/// </item>
/// <item>
/// <description>
/// Lines outside a change keep their tokenization state, and the changed region is re-read and invalidated.
/// After each handled change, the snapshot, the model's line-state list, and the document agree on the line count.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="GetNumberOfLines"/>, <see cref="GetLineLength"/>,
/// and <see cref="GetLineTextIncludingTerminators"/> are safe to call from any thread, because a private lock
/// guards the snapshot and those members only read it. A tokenizer-thread read can briefly observe an update in flight,
/// but an out-of-range read yields empty text and a zero length instead of throwing.
/// </description>
/// </item>
/// <item>
/// <description>
/// Document change handling runs on the thread that owns the document, and <see cref="Dispose"/> detaches that handler,
/// so a change that starts after Dispose is dropped instead of mutating the snapshot or enqueuing work
/// into a disposed model.
/// </description>
/// </item>
/// <item>
/// <description>
/// A line list backs exactly one <see cref="TMModel"/>, because a model binds its line list when it is constructed
/// and a second model would replace the first model's binding.
/// </description>
/// </item>
/// <item>
/// <description>
/// Disposing the model also disposes this list, and <see cref="Dispose"/> is idempotent. A list disposed
/// without its model keeps the model alive but freezes tokenization on the last snapshot, so dispose the model
/// before dropping the list.
/// </description>
/// </item>
/// </list>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The base list declares Dispose, which releases the thread local under the lock of the reads."
)]
internal sealed class TextMateDocumentLineList : AbstractLineList
{
	// The line feed that ends every snapshot line. TextMateSharp appends one to a line that lacks it, and VS Code tokenizes every line of its model as
	// the line content followed by a line feed, so a grammar pattern such as `$` or `\n` sees the same text for every document terminator.
	private const string SyntheticLineFeed = "\n";

	private readonly TextDocument _document;
	private readonly object _syncRoot = new();
	private readonly List<string> _lineTexts = [];

	// Set once by Dispose so a document change that starts after disposal cannot mutate the snapshot or enqueue
	// work into a model that is already disposed. A change already inside the lock when Dispose runs still finishes.
	private int _isDisposed;

	// The tokenizer reads a line, tokenizes it without a lock, and then stores the tokens and marks the line valid, so a document
	// change that lands in between has its invalidation overwritten by tokens of the text before the change. The generation counts
	// the document changes, and each thread keeps the oldest generation at which it read a line since it last published tokens.
	private readonly ThreadLocal<int> _oldestReadGeneration = new(static () => int.MaxValue);
	private int _changeGeneration;

	/// <param name="document">The document whose lines are tracked.</param>
	internal TextMateDocumentLineList(TextDocument document)
	{
		_document = document;

		InitializeSnapshot();

		_document.Changed += HandleDocumentChanged;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The snapshot is always current, so this member only marks the line for re-tokenization; it never re-reads
	/// the document.
	/// </remarks>
	public override void UpdateLine(int lineIndex) => InvalidateLine(lineIndex);

	/// <inheritdoc/>
	public override int GetNumberOfLines()
	{
		lock (_syncRoot)
			return _lineTexts.Count;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Unlike the base contract, an out-of-range index yields an empty line instead of throwing.
	/// The tokenizer can probe an index that a concurrent document update has already removed, and an empty line lets
	/// that read complete so the failed line is re-tokenized by the next pass.
	/// </remarks>
	public override LineText GetLineTextIncludingTerminators(int lineIndex)
	{
		lock (_syncRoot)
		{
			// The tokenizer can still read after the dispose, when the thread local is already released.
			if (Volatile.Read(ref _isDisposed) == 0)
				_oldestReadGeneration.Value = Math.Min(_oldestReadGeneration.Value, _changeGeneration);

			// The empty line is a tolerant sentinel, not a real line: callers must pass an index in
			// 0..GetNumberOfLines()-1, and this leniency exists only so the tokenizer's probe of a line a
			// concurrent update has already removed completes.
			if (lineIndex < 0 || lineIndex >= _lineTexts.Count)
				return new LineText(string.Empty);

			return new LineText(_lineTexts[lineIndex]);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Unlike the base contract, an out-of-range index yields zero instead of throwing;
	/// see <see cref="GetLineTextIncludingTerminators"/> for the rationale.
	/// </remarks>
	public override int GetLineLength(int lineIndex)
	{
		lock (_syncRoot)
		{
			// Zero pairs with GetLineTextIncludingTerminators' tolerant sentinel; see the caller contract
			// documented there.
			if (lineIndex < 0 || lineIndex >= _lineTexts.Count)
				return 0;

			return _lineTexts[lineIndex].Length;
		}
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
			return;

		_document.Changed -= HandleDocumentChanged;

		// A read holds the lock while it uses the thread local, so the release waits for it and later reads see the flag.
		lock (_syncRoot)
			_oldestReadGeneration.Dispose();
	}

	/// <summary>
	/// Invalidates the lines of a published token change again when a document change landed while the publishing
	/// thread was tokenizing them.
	/// </summary>
	/// <param name="published">The token change that the model published from the calling thread.</param>
	/// <remarks>
	/// <para>
	/// The model stores the tokens of a line without checking whether the line was invalidated after its text was read,
	/// so a change that lands during the tokenization leaves the line valid with the tokens of the text
	/// before the change, and nothing queues it again. The first line of a document that gets its text right
	/// after tokenization starts is the usual victim.
	/// </para>
	/// <para>
	/// Call it from the model's token-change listener, which the model invokes on the thread that tokenized the lines.
	/// A call from a thread that read no line, or whose reads all followed the last change, does nothing.
	/// </para>
	/// </remarks>
	internal void RevalidateAcrossChanges(ModelTokensChangedEvent published)
	{
		int oldestRead;

		lock (_syncRoot)
		{
			if (Volatile.Read(ref _isDisposed) != 0)
				return;

			oldestRead = _oldestReadGeneration.Value;
			_oldestReadGeneration.Value = int.MaxValue;
		}

		if (oldestRead >= Volatile.Read(ref _changeGeneration))
			return;

		if (published.Ranges is not { Count: > 0 } ranges || ranges.Any(range => range.FromLineNumber < 1))
		{
			InvalidateLineRange(0, int.MaxValue - 1);
			return;
		}

		foreach (var range in ranges)
			InvalidateLineRange(range.FromLineNumber - 1, range.ToLineNumber - 1);
	}

	private void HandleDocumentChanged(object? sender, DocumentChangeEventArgs e)
	{
		int invalidatedStartLineIndex;
		int invalidatedEndLineIndex;

		// Lock-order contract: TextMateSharp's model acquires its own lock before calling into
		// IModelLines, so this list's lock must never be held while calling back into the model
		// (the order is always model lock -> list lock, never the reverse). The disposed check is inside
		// the lock so a change that starts after Dispose returns before the snapshot is mutated.
		lock (_syncRoot)
		{
			if (Volatile.Read(ref _isDisposed) != 0)
				return;

			(invalidatedStartLineIndex, invalidatedEndLineIndex) = ApplyChange(e);
			_changeGeneration++;
		}

		// Enqueuing re-checks the flag because a dispose can land after the lock is released.
		if (Volatile.Read(ref _isDisposed) != 0)
			return;

		// Outside _syncRoot, InvalidateLineRange marks the whole range under one model lock and signal. Every line of the
		// changed region is invalidated, because new lines can land on slots of removed lines whose end state may match
		// their predecessor's, so a forward walk alone could keep stale tokens. Lines after the region keep their state,
		// and the tokenizer walks on once an end state changes.
		if (invalidatedEndLineIndex >= invalidatedStartLineIndex)
			InvalidateLineRange(invalidatedStartLineIndex, invalidatedEndLineIndex);
	}

	/// <summary>
	/// Applies a document change to the snapshot and the model's line-state slots, and returns the inclusive line range
	/// whose tokenization state must be invalidated.
	/// </summary>
	/// <param name="change">The document change to apply.</param>
	/// <returns>The zero-based inclusive line range to invalidate.</returns>
	/// <remarks>
	/// A snapshot line carries no document terminator, so a line is affected exactly when the change touches
	/// its content or the terminator that joins it to its neighbor. Those are the lines from the one that contains
	/// the change start to the one that contains the end of the inserted text, both read from the new document.
	/// The text after the change end is identical in the old and the new document, so the lines
	/// after that last line are the same in number and content; only the lines in between are replaced, plus the line
	/// before them when the change removes no line.
	/// </remarks>
	private (int StartLineIndex, int EndLineIndex) ApplyChange(DocumentChangeEventArgs change)
	{
		int oldLineCount = _lineTexts.Count;
		int newLineCount = _document.LineCount;

		int firstLineIndex = _document.GetLineByOffset(change.Offset).LineNumber - 1;
		int lastLineIndex = _document.GetLineByOffset(change.Offset + change.InsertionLength).LineNumber - 1;

		int tailLineCount = newLineCount - 1 - lastLineIndex;
		int oldTailFirstLineIndex = oldLineCount - tailLineCount;
		int newTailFirstLineIndex = lastLineIndex + 1;

		// An insertion inside a CRLF pair adds a line without removing one, since the old line that the carriage return ended
		// is unchanged. No old slot would be kept, and a fresh slot has no entering state, so the line before the insertion
		// joins the replaced region: its slot is kept, and its state enters the first new line.
		if (oldTailFirstLineIndex == firstLineIndex)
			firstLineIndex--;

		Debug.Assert(firstLineIndex >= 0, "A change that removes no line starts after the first line.");

		Debug.Assert(
			oldTailFirstLineIndex > firstLineIndex,
			"The replaced region keeps at least one old line, so a slot carries the entering state."
		);

		ReplaceSnapshotLines(firstLineIndex, oldTailFirstLineIndex - firstLineIndex, newTailFirstLineIndex - firstLineIndex);

		// The tail slots stay bound to their lines: slots are inserted ahead of the tail, or removed from the end of the
		// replaced region, so that the old tail slots land on the new indexes. The remaining replaced slots are re-tokenized, and
		// the first keeps the state that entered the region, which its new first line must start from.
		ApplySlotDelta(oldTailFirstLineIndex, newTailFirstLineIndex, newLineCount - oldLineCount);

		return (firstLineIndex, lastLineIndex);
	}

	private void InitializeSnapshot()
	{
		lock (_syncRoot)
		{
			for (int i = 0; i < _document.LineCount; i++)
			{
				_lineTexts.Add(ReadDocumentLineText(i));
				AddLine(i);
			}
		}
	}

	private void ReplaceSnapshotLines(int startLineIndex, int removedLineCount, int insertedLineCount)
	{
		var insertedLines = new List<string>(insertedLineCount);

		for (int i = 0; i < insertedLineCount; i++)
			insertedLines.Add(ReadDocumentLineText(startLineIndex + i));

		_lineTexts.RemoveRange(startLineIndex, removedLineCount);
		_lineTexts.InsertRange(startLineIndex, insertedLines);
	}

	/// <summary>
	/// Reconciles the model's line-state slots with a line-count delta so every surviving line keeps the state object
	/// that belongs to it.
	/// </summary>
	/// <param name="oldTailFirstLineIndex">The old index of the first line that survives the change.</param>
	/// <param name="slotRemovalStartIndex">
	/// The index where removal starts for a shrinking change: the first line that survives the change.
	/// </param>
	/// <param name="lineDelta">The signed line-count delta.</param>
	private void ApplySlotDelta(int oldTailFirstLineIndex, int slotRemovalStartIndex, int lineDelta)
	{
		// AddLine/RemoveLine only mutate the model's private line-state list and never call back into the model.
		if (lineDelta > 0)
		{
			for (int i = 0; i < lineDelta; i++)
				AddLine(oldTailFirstLineIndex);
		}
		else if (lineDelta < 0)
		{
			for (int i = 0; i < -lineDelta; i++)
				RemoveLine(slotRemovalStartIndex);
		}
	}

	/// <summary>
	/// Reads a document line's content and ends it with the line feed the tokenizer expects after every line.
	/// </summary>
	/// <param name="lineIndex">The zero-based index of the line.</param>
	/// <returns>The line's text without its document terminator, followed by one line feed.</returns>
	private string ReadDocumentLineText(int lineIndex)
	{
		// A TextDocument always exposes at least one line, so the index is always in range.
		DocumentLine line = _document.GetLineByNumber(lineIndex + 1);
		return _document.GetText(line.Offset, line.Length) + SyntheticLineFeed;
	}
}

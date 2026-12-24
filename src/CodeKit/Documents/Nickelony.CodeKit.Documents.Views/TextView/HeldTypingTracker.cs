namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Holds whose typing a text view holds back, and the text that each typist but the last one left, so the view
/// publishes the typing of each on its own.
/// </summary>
internal sealed class HeldTypingTracker
{
	private readonly Queue<(string Text, DocumentTypingContext Typing)> _finished = [];

	private DocumentTypingContext? _last;
	private string? _lastText;

	/// <summary>Whether an earlier typist left a text that is not published yet.</summary>
	internal bool HasFinished => _finished.Count > 0;

	/// <summary>Notes a change of the text.</summary>
	/// <param name="typing">Who made the change, or <see langword="null"/> when no recorder says who types.</param>
	/// <param name="text">The text after the change.</param>
	internal void Note(DocumentTypingContext? typing, string text)
	{
		if (_last is { } last && _lastText is { } lastText && typing?.IsOneStepWith(last) != true)
			_finished.Enqueue((lastText, last));

		_last = typing;
		_lastText = text;
	}

	/// <summary>Takes the oldest text to publish, which is the one that the view shows when one typist wrote it all.</summary>
	/// <param name="shownText">The text that the view shows.</param>
	internal (string Text, DocumentTypingContext? Typing) TakeNext(string shownText)
	{
		if (_finished.TryDequeue(out (string Text, DocumentTypingContext Typing) finished))
			return finished;

		_lastText = null;
		return (shownText, _last);
	}

	/// <summary>
	/// Forgets the texts of the earlier typists, because the text they were typed into is no longer the one of the
	/// document. The last typist then has all the typing that the view holds back.
	/// </summary>
	internal void DropFinished()
	{
		_finished.Clear();
		_lastText = null;
	}
}

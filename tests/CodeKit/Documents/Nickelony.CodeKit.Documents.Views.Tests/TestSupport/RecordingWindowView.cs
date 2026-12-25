using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A text view with no editor engine that records its changes through a <see cref="DocumentRecordingLease"/>, on a
/// dispatcher of its own.
/// </summary>
internal sealed class RecordingWindowView(string viewId, IUiDispatcher dispatcher, TimeSpan? publishDebounceDelay = null)
	: DocumentTextViewBase(viewId, dispatcher, publishDebounceDelay)
{
	private DocumentHistoryTracker? _histories;
	private DocumentRecordingLease? _recording;

	internal string Text { get; private set; } = string.Empty;

	/// <summary>Runs after the view replaced its text, as a handler of the host does.</summary>
	internal Action? OnReplaced { get; set; }

	protected override bool IsReadOnly { get; set; }

	/// <summary>Joins the recorders of the document that the view shows.</summary>
	internal void Join(DocumentHistoryTracker histories, Func<string?>? resolveAuthor = null)
	{
		_histories = histories;
		_recording = histories.JoinRecording(DocumentUri!, view: this, granted: Take, resolveAuthor);
	}

	/// <summary>Gives the recording to the next recorder in line.</summary>
	internal void Leave() => _recording?.Release(Text);

	/// <summary>Changes the text as a user does; call it on the thread of the view.</summary>
	internal void Type(string text)
	{
		Change(text);
		HandleTextChanged();
	}

	protected override string ReadText() => Text;

	protected override void ReplaceText(string text)
	{
		Change(text);
		OnReplaced?.Invoke();
	}

	private void Take(string? expectedText)
	{
		if (expectedText is not null)
			Record(expectedText, Text);
	}

	private void Change(string text)
	{
		string before = Text;
		Text = text;

		Record(before, text);
	}

	private void Record(string before, string text)
	{
		if (_recording is not { IsRecording: true } recording || _histories is not { } histories || before == text)
			return;

		if (histories.UndoTracker.RunningEntry is null || recording.IsTakingTyping)
			recording.Record(author => histories.CreateTextEntry(recording.History, "Edit", before, text, author));
	}
}

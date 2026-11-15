using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Provides the history whose recording a recorder gave up.</summary>
/// <param name="history">The history that has no recorder now.</param>
/// <param name="expectedText">
/// The text that the history expects the document to have, or <see langword="null"/> when the releasing recorder did not say.
/// </param>
public sealed class RecordingReleasedEventArgs(UndoHistory history, string? expectedText = null) : EventArgs
{
	/// <summary>The history that has no recorder now, which the recorder of another view can claim.</summary>
	public UndoHistory History { get; } = history ?? throw new ArgumentNullException(nameof(history));

	/// <summary>
	/// The text that the entries of the history left in the document, which the recorder that claims the recording compares
	/// its own view with, or <see langword="null"/> when the releasing recorder did not say.
	/// </summary>
	public string? ExpectedText { get; } = expectedText;
}

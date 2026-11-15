using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Provides the history whose recording a recorder gave up.</summary>
/// <param name="history">The history that has no recorder now.</param>
public sealed class RecordingReleasedEventArgs(UndoHistory history) : EventArgs
{
	/// <summary>The history that has no recorder now, which the recorder of another view can claim.</summary>
	public UndoHistory History { get; } = history ?? throw new ArgumentNullException(nameof(history));
}

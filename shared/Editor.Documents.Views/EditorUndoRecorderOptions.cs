#if AVALONIA
namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>Chooses how an <see cref="EditorUndoRecorder"/> joins the changes of an editor into steps.</summary>
public sealed record EditorUndoRecorderOptions
{
	private readonly TimeSpan _typingMergeWindow = TimeSpan.FromSeconds(1);

	/// <summary>
	/// How long a pause between two typed characters still joins them into one step;
	/// <see cref="TimeSpan.Zero"/> turns the merge off.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// Only a run of single characters typed one after the other, or deleted one after the other, merges,
	/// and a save, an undo, a redo, a barrier and a command seal the step. The default is one second.
	/// </remarks>
	public TimeSpan TypingMergeWindow
	{
		get => _typingMergeWindow;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
			_typingMergeWindow = value;
		}
	}

	/// <summary>
	/// The clock that measures the pause between two typed characters, or <see langword="null"/> for the system clock.
	/// </summary>
	public TimeProvider? TimeProvider { get; init; }

	/// <summary>The options with the default merge window and the system clock.</summary>
	public static EditorUndoRecorderOptions Default { get; } = new();
}

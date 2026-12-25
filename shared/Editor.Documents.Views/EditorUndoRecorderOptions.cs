#if AVALONIA
namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>
/// Chooses how an <see cref="EditorUndoRecorder"/> joins the changes of an editor into steps, and whose steps they are.
/// </summary>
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

	/// <summary>
	/// Names whoever works in the editor, or <see langword="null"/> for an editor whose undo and redo act on the whole history
	/// and whose changes belong to the author that has no name.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host with several authors passes the function that it gives its undo commands, so a key in the editor and a menu item
	/// act on the same step. The recorder asks it in the flow of each gesture and of each change of the text, also of one that
	/// the view holds back until somebody else publishes it. A change inside an open group belongs to the author of the group.
	/// </para>
	/// <para>
	/// A function that returns <see langword="null"/> names the author that has no name. It answers at once, and a blank name is
	/// a defect of the host, which throws an <see cref="ArgumentException"/> where it is asked.
	/// </para>
	/// </remarks>
	public Func<string?>? ResolveAuthor { get; init; }

	/// <summary>The options with the default merge window, the system clock and no author.</summary>
	public static EditorUndoRecorderOptions Default { get; } = new();
}

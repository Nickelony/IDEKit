using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.Undo;

/// <summary>The entry that <see cref="UndoEntryFactory"/> builds from delegates.</summary>
internal sealed class UndoDelegateEntry(string description, Func<CancellationToken, ValueTask> undoAsync, Func<CancellationToken, ValueTask>? redoAsync)
	: IUndoEntry
{
	public string Description => description;

	public string? Author { get; init; }

	public UndoPlaces Places { get; init; } = UndoPlaces.Everything;

	public bool CanRedo => redoAsync is not null;

	public long EstimatedBytes { get; init; }

	// A check of one direction says nothing about the other one.
	public bool ChecksContent => CheckUndo is not null && (CheckRedo is not null || !CanRedo);

	internal Func<UndoReadiness>? CheckUndo { get; init; }

	internal Func<UndoReadiness>? CheckRedo { get; init; }

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(CheckUndo?.Invoke() ?? UndoReadiness.Ready);

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(CheckRedo?.Invoke() ?? UndoReadiness.Ready);

	public ValueTask UndoAsync(CancellationToken cancellationToken) => undoAsync(cancellationToken);

	public ValueTask RedoAsync(CancellationToken cancellationToken) =>
		redoAsync?.Invoke(cancellationToken) ?? throw new InvalidOperationException($"'{description}' cannot be done again.");

	/// <summary>Refuses an <c>async</c> method or lambda that returns nothing.</summary>
	/// <remarks>
	/// It comes back at its first <c>await</c>, so the history would go on while it still changes the document, and an exception
	/// that it throws later reaches nobody.
	/// </remarks>
	/// <param name="callback">What the host handed over for work that is done once the call returns.</param>
	/// <param name="paramName">The argument that brought it.</param>
	/// <exception cref="ArgumentException"><paramref name="callback"/> is such a method.</exception>
	internal static void ThrowIfAsyncVoid(Delegate callback, string paramName)
	{
		if (callback.Method.ReturnType == typeof(void) && callback.Method.IsDefined(typeof(AsyncStateMachineAttribute), inherit: false))
			throw new ArgumentException("An async method that returns nothing ends before its work does, and nobody can wait for it.", paramName);
	}
}

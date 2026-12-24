using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Creates the entries of changes that need no class of their own: two delegates, synchronous or asynchronous,
/// make one entry.
/// </summary>
/// <remarks>
/// A synchronous entry runs on the dispatcher of its history
/// when that history names one, and on the calling thread otherwise. An entry that has an undo and no redo leaves the
/// history on its undo, as <see cref="IUndoEntry.CanRedo"/> describes. A host with several authors names the places and
/// the author, and any other host leaves both out. A host that calls <see cref="UndoHistory.ClearOwnEntries"/> gives the
/// checks, or the steps next to a forgotten one never run again.
/// </remarks>
public static class UndoEntryFactory
{
	private const string OverloadJustification =
		"The overloads differ in their required delegates, synchronous or asynchronous, and share the optional parameters behind them, so a call binds to one of them.";

	/// <summary>Creates an entry from two synchronous delegates.</summary>
	/// <param name="description">The text of the change, such as "Delete room".</param>
	/// <param name="undo">Reverts the change.</param>
	/// <param name="redo">Does the change again.</param>
	/// <param name="places">
	/// What the change touched, as <see cref="IUndoEntry.Places"/> promises it; <see cref="UndoPlaces.Everything"/> when
	/// <see langword="null"/>.
	/// </param>
	/// <param name="author">
	/// Who made the change, or <see langword="null"/> for the author that has no name.
	/// </param>
	/// <param name="checkUndo">
	/// Compares what the places hold with what the change left there and answers whether the undo can run, or
	/// <see langword="null"/> for an entry that does not look.
	/// </param>
	/// <param name="checkRedo">
	/// Compares what the places hold with what the undo left there and answers whether the redo can run, or
	/// <see langword="null"/> for an entry that does not look.
	/// </param>
	/// <param name="estimatedBytes">
	/// The number of bytes that the delegates keep alive, which <see cref="UndoHistoryOptions.MaxEstimatedBytes"/> counts.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="undo"/> or <paramref name="redo"/> is <see langword="null"/>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry Create(
		string description,
		Action undo,
		Action redo,
		UndoPlaces? places = null,
		string? author = null,
		Func<UndoReadiness>? checkUndo = null,
		Func<UndoReadiness>? checkRedo = null,
		long estimatedBytes = 0
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		ArgumentNullException.ThrowIfNull(undo);
		ArgumentNullException.ThrowIfNull(redo);

		return Create(description, ToAsync(undo), ToAsync(redo), places, author, checkUndo, checkRedo, estimatedBytes);
	}

	/// <summary>Creates an entry from two asynchronous delegates.</summary>
	/// <param name="description">The text of the change, such as "Move 3 files".</param>
	/// <param name="undoAsync">Reverts the change.</param>
	/// <param name="redoAsync">Does the change again.</param>
	/// <param name="places">
	/// What the change touched, as <see cref="IUndoEntry.Places"/> promises it; <see cref="UndoPlaces.Everything"/> when
	/// <see langword="null"/>.
	/// </param>
	/// <param name="author">
	/// Who made the change, or <see langword="null"/> for the author that has no name.
	/// </param>
	/// <param name="checkUndo">
	/// Compares what the places hold with what the change left there and answers whether the undo can run, or
	/// <see langword="null"/> for an entry that does not look.
	/// </param>
	/// <param name="checkRedo">
	/// Compares what the places hold with what the undo left there and answers whether the redo can run, or
	/// <see langword="null"/> for an entry that does not look.
	/// </param>
	/// <param name="estimatedBytes">
	/// The number of bytes that the delegates keep alive, which <see cref="UndoHistoryOptions.MaxEstimatedBytes"/> counts.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="undoAsync"/> or <paramref name="redoAsync"/> is <see langword="null"/>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry Create(
		string description,
		Func<CancellationToken, ValueTask> undoAsync,
		Func<CancellationToken, ValueTask> redoAsync,
		UndoPlaces? places = null,
		string? author = null,
		Func<UndoReadiness>? checkUndo = null,
		Func<UndoReadiness>? checkRedo = null,
		long estimatedBytes = 0
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		ArgumentNullException.ThrowIfNull(undoAsync);
		ArgumentNullException.ThrowIfNull(redoAsync);

		UndoAuthorKey.ThrowIfBlank(author);

		return new UndoDelegateEntry(description, undoAsync, redoAsync)
		{
			Author = author,
			Places = places ?? UndoPlaces.Everything,
			CheckUndo = checkUndo,
			EstimatedBytes = estimatedBytes,
			CheckRedo = checkRedo,
		};
	}

	/// <summary>Creates an entry that can be undone and never done again, from one synchronous delegate.</summary>
	/// <param name="description">The text of the change, such as "Create room".</param>
	/// <param name="undo">Reverts the change.</param>
	/// <param name="places">
	/// What the change touched, as <see cref="IUndoEntry.Places"/> promises it; <see cref="UndoPlaces.Everything"/> when
	/// <see langword="null"/>.
	/// </param>
	/// <param name="author">
	/// Who made the change, or <see langword="null"/> for the author that has no name.
	/// </param>
	/// <param name="checkUndo">
	/// Compares what the places hold with what the change left there and answers whether the undo can run, or
	/// <see langword="null"/> for an entry that does not look.
	/// </param>
	/// <param name="estimatedBytes">
	/// The number of bytes that the delegates keep alive, which <see cref="UndoHistoryOptions.MaxEstimatedBytes"/> counts.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="undo"/> is <see langword="null"/>.</exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry CreateWithoutRedo(
		string description,
		Action undo,
		UndoPlaces? places = null,
		string? author = null,
		Func<UndoReadiness>? checkUndo = null,
		long estimatedBytes = 0
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(undo);

		return CreateWithoutRedo(description, ToAsync(undo), places, author, checkUndo, estimatedBytes);
	}

	/// <summary>Creates an entry that can be undone and never done again, from one asynchronous delegate.</summary>
	/// <param name="description">The text of the change, such as "Create room".</param>
	/// <param name="undoAsync">Reverts the change.</param>
	/// <param name="places">
	/// What the change touched, as <see cref="IUndoEntry.Places"/> promises it; <see cref="UndoPlaces.Everything"/> when
	/// <see langword="null"/>.
	/// </param>
	/// <param name="author">
	/// Who made the change, or <see langword="null"/> for the author that has no name.
	/// </param>
	/// <param name="checkUndo">
	/// Compares what the places hold with what the change left there and answers whether the undo can run, or
	/// <see langword="null"/> for an entry that does not look.
	/// </param>
	/// <param name="estimatedBytes">
	/// The number of bytes that the delegates keep alive, which <see cref="UndoHistoryOptions.MaxEstimatedBytes"/> counts.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="undoAsync"/> is <see langword="null"/>.</exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry CreateWithoutRedo(
		string description,
		Func<CancellationToken, ValueTask> undoAsync,
		UndoPlaces? places = null,
		string? author = null,
		Func<UndoReadiness>? checkUndo = null,
		long estimatedBytes = 0
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(undoAsync);
		UndoAuthorKey.ThrowIfBlank(author);

		return new UndoDelegateEntry(description, undoAsync, redoAsync: null)
		{
			Author = author,
			Places = places ?? UndoPlaces.Everything,
			CheckUndo = checkUndo,
			EstimatedBytes = estimatedBytes,
		};
	}

	private static Func<CancellationToken, ValueTask> ToAsync(Action action)
	{
		return _ =>
		{
			action();
			return ValueTask.CompletedTask;
		};
	}
}

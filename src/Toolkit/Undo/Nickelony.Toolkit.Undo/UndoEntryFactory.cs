using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Creates the entries of changes that need no class of their own: two delegates, synchronous or asynchronous,
/// make one entry.
/// </summary>
/// <remarks>
/// <para>
/// A run waits for the <see cref="Task"/> of a delegate, with a token or without one, so a lambda that starts work and is not to
/// be waited for has a body in braces. A lambda that answers a <see cref="ValueTask"/> takes the token, because without one it
/// counts as a synchronous delegate and nobody waits for its answer.
/// </para>
/// <para>
/// A synchronous entry runs on the dispatcher of its history when that history names one, and on the calling thread
/// otherwise. An entry that has an undo and no redo leaves the history on its undo, as <see cref="IUndoEntry.CanRedo"/>
/// describes. A host with several authors names the places and the author, and any other host leaves both out. A host that
/// calls <see cref="UndoHistory.ClearOwnEntries"/> gives the checks, or the steps next to a forgotten one never run again.
/// </para>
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
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, <paramref name="author"/> is empty
	/// or whitespace-only, or a synchronous delegate is an <c>async</c> method that returns nothing.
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

	/// <summary>Creates an entry from two asynchronous delegates that take no token.</summary>
	/// <inheritdoc cref="Create(string, Func{CancellationToken, ValueTask}, Func{CancellationToken, ValueTask}, UndoPlaces?, string?, Func{UndoReadiness}?, Func{UndoReadiness}?, long)" path="/param|/exception"/>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry Create(
		string description,
		Func<Task> undoAsync,
		Func<Task> redoAsync,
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

		return Create(description, ToAsync(undoAsync), ToAsync(redoAsync), places, author, checkUndo, checkRedo, estimatedBytes);
	}

	/// <summary>Creates an entry whose undo is asynchronous and whose redo is not.</summary>
	/// <inheritdoc cref="Create(string, Func{CancellationToken, ValueTask}, Func{CancellationToken, ValueTask}, UndoPlaces?, string?, Func{UndoReadiness}?, Func{UndoReadiness}?, long)" path="/param[@name!='redoAsync']"/>
	/// <inheritdoc cref="Create(string, Action, Action, UndoPlaces?, string?, Func{UndoReadiness}?, Func{UndoReadiness}?, long)" path="/param[@name='redo']"/>
	/// <inheritdoc cref="Create(string, Action, Action, UndoPlaces?, string?, Func{UndoReadiness}?, Func{UndoReadiness}?, long)" path="/exception[@cref='T:System.ArgumentException']"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="undoAsync"/> or <paramref name="redo"/> is <see langword="null"/>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry Create(
		string description,
		Func<Task> undoAsync,
		Action redo,
		UndoPlaces? places = null,
		string? author = null,
		Func<UndoReadiness>? checkUndo = null,
		Func<UndoReadiness>? checkRedo = null,
		long estimatedBytes = 0
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		ArgumentNullException.ThrowIfNull(undoAsync);
		ArgumentNullException.ThrowIfNull(redo);

		return Create(description, ToAsync(undoAsync), ToAsync(redo), places, author, checkUndo, checkRedo, estimatedBytes);
	}

	/// <summary>Creates an entry whose redo is asynchronous and whose undo is not.</summary>
	/// <inheritdoc cref="Create(string, Func{CancellationToken, ValueTask}, Func{CancellationToken, ValueTask}, UndoPlaces?, string?, Func{UndoReadiness}?, Func{UndoReadiness}?, long)" path="/param[@name!='undoAsync']"/>
	/// <inheritdoc cref="Create(string, Action, Action, UndoPlaces?, string?, Func{UndoReadiness}?, Func{UndoReadiness}?, long)" path="/param[@name='undo']"/>
	/// <inheritdoc cref="Create(string, Action, Action, UndoPlaces?, string?, Func{UndoReadiness}?, Func{UndoReadiness}?, long)" path="/exception[@cref='T:System.ArgumentException']"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="undo"/> or <paramref name="redoAsync"/> is <see langword="null"/>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry Create(
		string description,
		Action undo,
		Func<Task> redoAsync,
		UndoPlaces? places = null,
		string? author = null,
		Func<UndoReadiness>? checkUndo = null,
		Func<UndoReadiness>? checkRedo = null,
		long estimatedBytes = 0
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		ArgumentNullException.ThrowIfNull(undo);
		ArgumentNullException.ThrowIfNull(redoAsync);

		return Create(description, ToAsync(undo), ToAsync(redoAsync), places, author, checkUndo, checkRedo, estimatedBytes);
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
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, <paramref name="author"/> is empty
	/// or whitespace-only, or a synchronous delegate is an <c>async</c> method that returns nothing.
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

	/// <summary>
	/// Creates an entry that can be undone and never done again, from one asynchronous delegate that takes no token.
	/// </summary>
	/// <inheritdoc cref="CreateWithoutRedo(string, Func{CancellationToken, ValueTask}, UndoPlaces?, string?, Func{UndoReadiness}?, long)" path="/param|/exception"/>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static IUndoEntry CreateWithoutRedo(
		string description,
		Func<Task> undoAsync,
		UndoPlaces? places = null,
		string? author = null,
		Func<UndoReadiness>? checkUndo = null,
		long estimatedBytes = 0
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(undoAsync);

		return CreateWithoutRedo(description, ToAsync(undoAsync), places, author, checkUndo, estimatedBytes);
	}

	private static Func<CancellationToken, ValueTask> ToAsync(Func<Task> action) => _ => new ValueTask(action());

	private static Func<CancellationToken, ValueTask> ToAsync(Action action, [CallerArgumentExpression(nameof(action))] string paramName = "")
	{
		UndoDelegateEntry.ThrowIfAsyncVoid(action, paramName);

		return _ =>
		{
			action();
			return ValueTask.CompletedTask;
		};
	}
}

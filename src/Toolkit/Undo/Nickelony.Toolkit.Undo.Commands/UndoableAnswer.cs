namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>The answer of a command that did a change, with the entry that takes the change back.</summary>
/// <typeparam name="TResult">The answer that the caller of the command sees.</typeparam>
/// <param name="Result">The answer that the caller of the command sees.</param>
/// <param name="Entry">
/// The entry that undoes and redoes the change, or <see langword="null"/> when nothing changed.
/// </param>
public sealed record UndoableAnswer<TResult>(TResult Result, IUndoEntry? Entry);

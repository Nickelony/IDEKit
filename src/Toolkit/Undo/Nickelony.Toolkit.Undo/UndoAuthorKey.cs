namespace Nickelony.Toolkit.Undo;

/// <summary>
/// An author that a call names, where a <see langword="null"/> author means that the call names none and a
/// <see langword="null"/> name means the author that has no name.
/// </summary>
internal readonly record struct UndoAuthorKey(string? Name);

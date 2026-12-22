using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// An author that a call names, where a <see langword="null"/> author means that the call names none and a
/// <see langword="null"/> name means the author that has no name.
/// </summary>
internal readonly record struct UndoAuthorKey(string? Name)
{
	/// <summary>
	/// Rejects an author that a call names with nothing in the name, because <see langword="null"/> stands for the author
	/// that has none.
	/// </summary>
	internal static void ThrowIfBlank(string? author, [CallerArgumentExpression(nameof(author))] string? paramName = null)
	{
		if (author is not null)
			ArgumentException.ThrowIfNullOrWhiteSpace(author, paramName);
	}
}

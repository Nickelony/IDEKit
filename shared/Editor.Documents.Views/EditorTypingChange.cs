#if AVALONIA
namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>The one-character change of an update, which a run of typing joins to the change before it.</summary>
/// <param name="IsInsertion">
/// <see langword="true"/> for a typed character, and <see langword="false"/> for a deleted one.
/// </param>
/// <param name="Offset">
/// The offset of the change, which for a run of insertions is the offset of its first character.
/// </param>
/// <param name="Length">The number of characters that the run inserted so far, or <c>1</c> for a deletion.</param>
internal readonly record struct EditorTypingChange(bool IsInsertion, int Offset, int Length)
{
	/// <summary>
	/// Whether <paramref name="next"/> continues this run: the next character after an insertion, or the character
	/// before or at a deletion.
	/// </summary>
	internal bool Continues(EditorTypingChange next) =>
		IsInsertion == next.IsInsertion && (IsInsertion ? next.Offset == Offset + Length : next.Offset == Offset - 1 || next.Offset == Offset);

	/// <summary>The run after it absorbed <paramref name="next"/>.</summary>
	internal EditorTypingChange Join(EditorTypingChange next) => IsInsertion ? this with { Length = Length + 1 } : this with { Offset = next.Offset };
}

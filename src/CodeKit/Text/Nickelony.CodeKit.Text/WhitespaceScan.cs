namespace Nickelony.CodeKit.Text;

/// <summary>Owns the space-and-tab predicate the indentation and trailing-whitespace primitives use.</summary>
/// <remarks>
/// Those primitives recognize only spaces and tabs, so unusual Unicode whitespace
/// is never consumed or removed silently; every other primitive follows <see cref="char.IsWhiteSpace(char)"/>,
/// so any Unicode whitespace counts. Do not apply both rules to one operation.
/// </remarks>
public static class WhitespaceScan
{
	/// <summary>Determines whether the character is a space or a tab.</summary>
	/// <param name="character">The character to inspect.</param>
	/// <returns>
	/// <see langword="true"/> for <c>' '</c> and <c>'\t'</c>; otherwise, <see langword="false"/>,
	/// including for every other Unicode whitespace.
	/// </returns>
	public static bool IsSpaceOrTab(char character) => character is ' ' or '\t';
}

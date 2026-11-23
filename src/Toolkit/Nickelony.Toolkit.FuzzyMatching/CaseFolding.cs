using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Folds one UTF-16 unit so that two units compare equal exactly when an ordinal ignore-case comparison does.</summary>
internal static class CaseFolding
{
	// Two units fold to the same value exactly when string.Equals with OrdinalIgnoreCase calls them equal. The invariant upper case matches it for
	// every unit except the long s, which the invariant upper case maps to S while string.Equals keeps it apart; a surrogate folds to itself.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static char Fold(char character) => character == '\x017F' ? character : char.ToUpperInvariant(character);
}

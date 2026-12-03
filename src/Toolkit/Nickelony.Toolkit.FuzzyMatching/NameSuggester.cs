using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// Finds the known names closest to a mistyped one, so a host can offer a correction for an unknown setting key,
/// command-line switch or command id.
/// </summary>
/// <remarks>
/// <para>
/// A name is close when <see cref="EditDistanceCalculator"/> measures at most <c>maxDistance</c> edits from the input to
/// it, where a swap of two neighboring characters costs 1. Both methods take the bound as an optional value, and
/// <see cref="GetDefaultMaxDistance"/> derives it from the length of the input when the host passes none.
/// </para>
/// <para>
/// Use <see cref="TryFindNearest"/> to correct the input when one name is clearly nearest, and <see cref="Suggest"/> to
/// list the names to offer. The methods are stateless and safe to call from several threads.
/// </para>
/// </remarks>
public static class NameSuggester
{
	// A name this far from the input is a different word, however long the input is.
	private const int MaxDefaultDistance = 3;

	// One more edit is allowed for every this many characters of the input.
	private const int CharactersPerEdit = 4;

	/// <summary>Derives the largest distance worth suggesting from the length of the typed name.</summary>
	/// <param name="inputLength">The length of the typed name in UTF-16 units, which is not negative.</param>
	/// <returns>
	/// <c>1</c> for an input of two or three characters, <c>2</c> for four to seven and <c>3</c> from eight on, which
	/// stays below the length of the input because a name that changes every character resembles nothing. It is
	/// <c>0</c> for an input of one character or none, which only a name that differs in case can match.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="inputLength"/> is negative.</exception>
	public static int GetDefaultMaxDistance(int inputLength)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(inputLength);
		return Math.Max(0, Math.Min(Math.Min(inputLength / CharactersPerEdit + 1, MaxDefaultDistance), inputLength - 1));
	}

	/// <summary>Finds the one known name that is nearest to the typed name, when no other name is as near.</summary>
	/// <param name="input">The typed name.</param>
	/// <param name="candidates">
	/// The known names, which may repeat; names that are equal under <paramref name="comparison"/> count once, as the
	/// first of them is spelled.
	/// </param>
	/// <param name="comparison">
	/// The comparison,
	/// which is <see cref="StringComparison.Ordinal"/> or <see cref="StringComparison.OrdinalIgnoreCase"/>.
	/// </param>
	/// <param name="nearest">
	/// The nearest name, exactly as listed, when the method returns <see langword="true"/>; otherwise,
	/// <see langword="null"/>.
	/// </param>
	/// <param name="maxDistance">
	/// The largest distance to accept, or <see langword="null"/> to take
	/// <see cref="GetDefaultMaxDistance"/> of the length of <paramref name="input"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when exactly one candidate is within <paramref name="maxDistance"/> and nearer than every
	/// other. It is <see langword="false"/> when none is within the bound, when two or more share the lowest distance, so
	/// the host lists them with <see cref="Suggest"/> instead of guessing, and for an empty input.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="input"/> or <paramref name="candidates"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="maxDistance"/> is negative, or <paramref name="comparison"/> is neither
	/// <see cref="StringComparison.Ordinal"/> nor <see cref="StringComparison.OrdinalIgnoreCase"/>.
	/// </exception>
	public static bool TryFindNearest(
		string input,
		IEnumerable<string> candidates,
		StringComparison comparison,
		[NotNullWhen(true)] out string? nearest,
		int? maxDistance = null
	)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(candidates);

		nearest = null;

		int bound = ResolveBound(input, comparison, maxDistance);

		if (input.Length == 0)
			return false;

		HashSet<string> seen = new(StringComparer.FromComparison(comparison));
		string? best = null;
		bool tied = false;

		foreach (string candidate in candidates)
		{
			if (!seen.Add(candidate))
				continue;

			// Only a candidate as near as the best one so far can still matter, so the bound shrinks with it.
			if (!EditDistanceCalculator.TryCalculate(source: input, target: candidate, maxDistance: bound, comparison, out int distance))
				continue;

			if (distance < bound || best is null)
			{
				bound = distance;
				best = candidate;
				tied = false;
			}
			else
			{
				tied = true;
			}
		}

		if (tied)
			return false;

		nearest = best;
		return best is not null;
	}

	/// <summary>Lists the known names within a distance of the typed name, nearest first.</summary>
	/// <param name="input">The typed name.</param>
	/// <param name="candidates">
	/// The known names, which may repeat; names that are equal under <paramref name="comparison"/> count once, as the
	/// first of them is spelled.
	/// </param>
	/// <param name="comparison">
	/// The comparison,
	/// which is <see cref="StringComparison.Ordinal"/> or <see cref="StringComparison.OrdinalIgnoreCase"/>.
	/// </param>
	/// <param name="maxDistance">
	/// The largest distance to include, or <see langword="null"/> to take
	/// <see cref="GetDefaultMaxDistance"/> of the length of <paramref name="input"/>.
	/// </param>
	/// <param name="maxSuggestions">
	/// The most suggestions to return, which is at least <c>1</c>; defaults to <c>3</c>.
	/// </param>
	/// <returns>
	/// The names within <paramref name="maxDistance"/>, ordered by distance, then by their order in
	/// <paramref name="candidates"/>, and cut to <paramref name="maxSuggestions"/>. The list is empty when none is
	/// close enough and for an empty input.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="input"/> or <paramref name="candidates"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="maxDistance"/> is negative, <paramref name="maxSuggestions"/> is less than <c>1</c>, or
	/// <paramref name="comparison"/> is neither <see cref="StringComparison.Ordinal"/> nor
	/// <see cref="StringComparison.OrdinalIgnoreCase"/>.
	/// </exception>
	public static IReadOnlyList<NameSuggestion> Suggest(
		string input,
		IEnumerable<string> candidates,
		StringComparison comparison,
		int? maxDistance = null,
		int maxSuggestions = 3
	)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(candidates);

		ArgumentOutOfRangeException.ThrowIfLessThan(maxSuggestions, 1);

		int bound = ResolveBound(input, comparison, maxDistance);

		if (input.Length == 0)
			return [];

		HashSet<string> seen = new(StringComparer.FromComparison(comparison));
		List<NameSuggestion> found = [];

		foreach (string candidate in candidates)
		{
			if (seen.Add(candidate) && EditDistanceCalculator.TryCalculate(source: input, target: candidate, maxDistance: bound, comparison, out int distance))
				found.Add(new NameSuggestion(candidate, distance));
		}

		// OrderBy is stable, so names of equal distance keep the order of the candidates.
		return [.. found.OrderBy(suggestion => suggestion.Distance).Take(maxSuggestions)];
	}

	// Validates the arguments the two methods share before any candidate is read, and settles the bound.
	private static int ResolveBound(string input, StringComparison comparison, int? maxDistance)
	{
		if (comparison is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase))
			throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "The comparison must be Ordinal or OrdinalIgnoreCase.");

		if (maxDistance is { } explicitBound)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(explicitBound, nameof(maxDistance));
			return explicitBound;
		}

		return GetDefaultMaxDistance(input.Length);
	}
}

namespace Nickelony.Toolkit.FuzzyMatching.Tests;

/// <summary>
/// Compares the approximate match with a full-table reference of the same costs, so the distance
/// and the end of the occurrence cannot drift from them, and with an independent search of every start for the start
/// of the range. The case folding is compared with <see cref="string.Equals(string, string, StringComparison)"/>
/// over every UTF-16 unit.
/// </summary>
[TestClass]
public sealed class ApproximateMatcherParityTests
{
	private const int Unreachable = int.MaxValue / 2;

	[TestMethod]
	public void Find_EveryShortStringOverASmallAlphabet_MatchesTheReferenceDistanceEndAndStart()
	{
		const string alphabet = "abc ";

		string[] queries = [.. Words(alphabet, maxLength: 3)];

		foreach (string text in Words(alphabet, maxLength: 5))
		{
			foreach (string query in queries)
			{
				ApproximateMatch actual = ApproximateMatcher.Find(query, text, StringComparison.Ordinal);
				int expectedDistance = ReferenceDistanceSubstring(text, query, out int referenceEnd);

				string input = $"query '{query}' in '{text}'";

				Assert.AreEqual(expectedDistance, actual.Distance, input);

				if (text.Length == 0 || query.Length == 0)
				{
					// The reference reports an end past the text for an empty text; the range is empty at offset 0 instead.
					Assert.AreEqual(new MatchRange(0, 0), actual.Range, input);
					continue;
				}

				Assert.AreEqual(referenceEnd, actual.Range.EndOffset, input);
				Assert.AreEqual(LatestOptimalStart(query, text, end: referenceEnd, distance: expectedDistance), actual.Range.Offset, input);
			}
		}
	}

	[TestMethod]
	public void Find_OrdinalIgnoreCase_OverBasicMultilingualPlaneLetters_EqualsOrdinalOverTheInvariantUpperCaseOfBothStrings()
	{
		// Capital and small a, e acute, sigma, final sigma and capital sigma, and a space: units that share an upper case without sharing a lower case.
		const string alphabet = "aA\U000000E9\U000000C9\U000003C3\U000003C2\U000003A3 ";

		string[] queries = [.. Words(alphabet, maxLength: 3)];

		foreach (string text in Words(alphabet, maxLength: 4))
		{
			foreach (string query in queries)
			{
				ApproximateMatch actual = ApproximateMatcher.Find(query, text, StringComparison.OrdinalIgnoreCase);
				ApproximateMatch expected = ApproximateMatcher.Find(query.ToUpperInvariant(), text.ToUpperInvariant(), StringComparison.Ordinal);

				Assert.AreEqual(expected, actual, $"query '{query}' in '{text}'");
			}
		}
	}

	[TestMethod]
	public void Find_OrdinalIgnoreCase_AgreesWithStringEqualsForEveryPairOfUtf16UnitsThatCanBeEqual()
	{
		// Two units that string.Equals calls equal have the same hash, so the pairs inside each hash bucket hold every such pair. The pairs that
		// share an invariant upper case hold every pair the matcher can call equal, because it folds a unit to its invariant upper case or to itself.
		var byHash = new Dictionary<int, List<char>>();
		var byUpperCase = new Dictionary<char, List<char>>();

		for (int code = 0; code <= char.MaxValue; code++)
		{
			char unit = (char)code;

			Add(byHash, unit.ToString().GetHashCode(StringComparison.OrdinalIgnoreCase), unit);
			Add(byUpperCase, char.ToUpperInvariant(unit), unit);
		}

		int pairs = 0;

		foreach (List<char> group in byHash.Values.Concat(byUpperCase.Values))
		{
			foreach (char first in group)
			{
				foreach (char second in group)
				{
					bool expected = string.Equals(first.ToString(), second.ToString(), StringComparison.OrdinalIgnoreCase);
					bool actual = ApproximateMatcher.Find(first.ToString(), second.ToString(), StringComparison.OrdinalIgnoreCase).Distance == 0;

					Assert.AreEqual(expected, actual, $"U+{(int)first:X4} and U+{(int)second:X4}");
					pairs++;
				}
			}
		}

		Assert.IsTrue(pairs > char.MaxValue, "Every unit is compared with itself at least.");

		static void Add<TKey>(Dictionary<TKey, List<char>> groups, TKey key, char unit)
			where TKey : notnull
		{
			if (!groups.TryGetValue(key, out List<char>? group))
				groups[key] = group = [];

			group.Add(unit);
		}
	}

	[TestMethod]
	[DataRow(254)]
	[DataRow(255)]
	[DataRow(256)]
	[DataRow(257)]
	public void Find_QueryAroundTheStackBufferLimit_MatchesTheReferenceDistanceEndAndStart(int queryLength)
	{
		// Four integers per query character plus four: 255 characters fill the 1024 integers of the stack buffer exactly, and 256 characters rent.
		var random = new Random(queryLength);

		string text = RandomString(random, "abc ", length: 400);
		char[] characters = text.Substring(60, queryLength).ToCharArray();

		for (int index = 5; index < characters.Length; index += 17)
			characters[index] = 'x';

		string query = new(characters);

		ApproximateMatch actual = ApproximateMatcher.Find(query, text, StringComparison.Ordinal);
		int expectedDistance = ReferenceDistanceSubstring(text, query, out int referenceEnd);

		Assert.AreEqual(expectedDistance, actual.Distance);
		Assert.AreEqual(referenceEnd, actual.Range.EndOffset);
		Assert.AreEqual(LatestOptimalStart(query, text, end: referenceEnd, distance: expectedDistance), actual.Range.Offset);
	}

	[TestMethod]
	public void Find_LongRandomStrings_MatchTheReferenceDistanceAndEnd()
	{
		var random = new Random(20260105);

		for (int round = 0; round < 12; round++)
		{
			string query = RandomString(random, "abc ", length: round < 6 ? 40 : 300);
			string text = RandomString(random, "abc ", length: 500);

			ApproximateMatch actual = ApproximateMatcher.Find(query, text, StringComparison.Ordinal);
			int expectedDistance = ReferenceDistanceSubstring(text, query, out int referenceEnd);

			Assert.AreEqual(expectedDistance, actual.Distance);
			Assert.AreEqual(referenceEnd, actual.Range.EndOffset);
		}
	}

	private static IEnumerable<string> Words(string alphabet, int maxLength)
	{
		List<string> words = [string.Empty];

		for (int index = 0; index < words.Count; index++)
		{
			if (words[index].Length == maxLength)
				continue;

			foreach (char character in alphabet)
				words.Add(words[index] + character);
		}

		return words;
	}

	private static string RandomString(Random random, string alphabet, int length)
	{
		return string.Create(
			length,
			(random, alphabet),

			static (span, state) =>
			{
				for (int index = 0; index < span.Length; index++)
					span[index] = state.alphabet[state.random.Next(state.alphabet.Length)];
			}
		);
	}

	// The last start whose own best path to the end costs the distance. Each start is searched alone, with the cost of starting there.
	private static int LatestOptimalStart(string query, string text, int end, int distance)
	{
		for (int start = end; start >= 0; start--)
		{
			if (CostFromStart(query, text, start, end) == distance)
				return start;
		}

		throw new InvalidOperationException($"No start reaches distance {distance} at end {end} for query '{query}' in '{text}'.");
	}

	private static int CostFromStart(string query, string text, int start, int end)
	{
		int[,] cost = new int[end - start + 1, query.Length + 1];

		cost[0, 0] = start == 0 || char.IsWhiteSpace(text[start - 1]) ? 0 : 1;

		for (int column = 1; column <= query.Length; column++)
			cost[0, column] = cost[0, column - 1] + 1;

		for (int row = 1; row <= end - start; row++)
		{
			cost[row, 0] = Unreachable;

			for (int column = 1; column <= query.Length; column++)
			{
				int substitution = cost[row - 1, column - 1] + (query[column - 1] == text[start + row - 1] ? 0 : 1);
				int deletion = cost[row - 1, column] + 1;
				int insertion = cost[row, column - 1] + 1;

				cost[row, column] = Math.Min(substitution, Math.Min(deletion, insertion));
			}
		}

		return cost[end - start, query.Length];
	}

	// The full-table algorithm: a row per text character, a column per query character, and the best end chosen over every row.
	private static int ReferenceDistanceSubstring(string searched, string find, out int endIndex)
	{
		endIndex = find.Length;

		if (searched.Length == 0)
			return find.Length;

		if (find.Length == 0)
			return 0;

		// Create lookup array
		int[,] lookup = new int[searched.Length + 1, find.Length + 1];

		for (int i = 0; i <= searched.Length; ++i)
			lookup[i, 0] = i == 0 || char.IsWhiteSpace(searched[i - 1]) ? 0 : 1; // Immediate deletions

		for (int i = 0; i <= find.Length; ++i)
			lookup[0, i] = i; // Immediate insertions

		// Iterate
		for (int i = 1; i <= searched.Length; ++i)
		{
			for (int j = 1; j <= find.Length; ++j)
			{
				lookup[i, j] = Math.Min(
					lookup[i - 1, j - 1] + (find[j - 1] == searched[i - 1] ? 0 : 1), //  Substitute

					Math.Min(
						lookup[i - 1, j] + 1, // Delete
						lookup[i, j - 1] + 1
					)
				); // Insert
			}
		}

		// Find best match
		int result = int.MaxValue;

		for (int i = 0; i <= searched.Length; ++i)
		{
			if (lookup[i, find.Length] < result)
			{
				result = lookup[i, find.Length];
				endIndex = i; // Insertions at the end are without cost
			}
		}

		return result;
	}
}

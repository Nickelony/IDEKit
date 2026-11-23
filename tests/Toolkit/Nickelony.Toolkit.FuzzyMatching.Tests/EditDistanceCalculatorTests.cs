namespace Nickelony.Toolkit.FuzzyMatching.Tests;

/// <summary>
/// Pins the cost of each edit, the swap of two neighboring characters, the early stop at the bound, the two case
/// choices and the empty strings of the whole-string edit distance.
/// </summary>
[TestClass]
public sealed class EditDistanceCalculatorTests
{
	[TestMethod]
	public void TryCalculate_NullString_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => EditDistanceCalculator.TryCalculate(null!, "a", 1, StringComparison.Ordinal, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => EditDistanceCalculator.TryCalculate("a", null!, 1, StringComparison.Ordinal, out _));
	}

	[TestMethod]
	[DataRow(-1)]
	[DataRow(int.MinValue)]
	public void TryCalculate_NegativeMaxDistance_Throws(int maxDistance) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			EditDistanceCalculator.TryCalculate("a", "a", maxDistance, StringComparison.Ordinal, out _)
		);

	[TestMethod]
	[DataRow(StringComparison.CurrentCulture)]
	[DataRow(StringComparison.CurrentCultureIgnoreCase)]
	[DataRow(StringComparison.InvariantCulture)]
	[DataRow(StringComparison.InvariantCultureIgnoreCase)]
	[DataRow((StringComparison)99)]
	public void TryCalculate_ComparisonThatIsNotOrdinal_Throws(StringComparison comparison) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EditDistanceCalculator.TryCalculate("a", "a", 1, comparison, out _));

	[TestMethod]
	public void TryCalculate_EqualStrings_AreAtDistanceZero()
	{
		AssertDistance(expected: 0, "verbose", "verbose");
		AssertDistance(expected: 0, "", "");
	}

	[TestMethod]
	public void TryCalculate_OneSubstitution_CostsOne() => AssertDistance(expected: 1, "level", "lexel");

	[TestMethod]
	public void TryCalculate_OneInsertionOrDeletion_CostsOne()
	{
		AssertDistance(expected: 1, "level", "levell");
		AssertDistance(expected: 1, "levell", "level");
		AssertDistance(expected: 1, "level", "evel");
		AssertDistance(expected: 1, "level", "leve");
	}

	[TestMethod]
	public void TryCalculate_SwapOfTwoNeighboringCharacters_CostsOne()
	{
		AssertDistance(expected: 1, "test", "tset");
		AssertDistance(expected: 1, "ab", "ba");
		AssertDistance(expected: 1, "abcd", "bacd");
		AssertDistance(expected: 1, "abcd", "abdc");
		AssertDistance(expected: 2, "abcd", "badc");
	}

	[TestMethod]
	public void TryCalculate_SwapOfCharactersThatAreNotNeighbors_CostsTwo() => AssertDistance(expected: 2, "abc", "cba");

	[TestMethod]
	public void TryCalculate_SubstringEditedTwice_IsNotAllowed() =>
		// The unrestricted Damerau-Levenshtein distance of these two is 2, by swapping and then inserting inside the swapped pair.
		AssertDistance(expected: 3, "ca", "abc");

	[TestMethod]
	public void TryCalculate_EmptyString_IsAtTheLengthOfTheOther()
	{
		AssertDistance(expected: 3, "", "abc");
		AssertDistance(expected: 3, "abc", "");
	}

	[TestMethod]
	public void TryCalculate_EmptyStringBeyondTheBound_IsRejected()
	{
		Assert.IsFalse(EditDistanceCalculator.TryCalculate("", "abc", 2, StringComparison.Ordinal, out int distance));
		Assert.AreEqual(0, distance);
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("", "abc", 3, StringComparison.Ordinal, out distance));
		Assert.AreEqual(3, distance);
	}

	[TestMethod]
	public void TryCalculate_MaxDistanceZero_AcceptsOnlyEqualStrings()
	{
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("same", "same", 0, StringComparison.Ordinal, out int distance));
		Assert.AreEqual(0, distance);

		Assert.IsFalse(EditDistanceCalculator.TryCalculate("same", "sane", 0, StringComparison.Ordinal, out distance));
		Assert.IsFalse(EditDistanceCalculator.TryCalculate("same", "sam", 0, StringComparison.Ordinal, out _));
		Assert.IsFalse(EditDistanceCalculator.TryCalculate("same", "smae", 0, StringComparison.Ordinal, out _));
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("", "", 0, StringComparison.Ordinal, out _));
		Assert.IsFalse(EditDistanceCalculator.TryCalculate("", "a", 0, StringComparison.Ordinal, out _));
	}

	[TestMethod]
	public void TryCalculate_DistanceAtTheBound_IsAcceptedAndOneBeyondIsNot()
	{
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("kitten", "sitting", 3, StringComparison.Ordinal, out int distance));
		Assert.AreEqual(3, distance);

		Assert.IsFalse(EditDistanceCalculator.TryCalculate("kitten", "sitting", 2, StringComparison.Ordinal, out distance));
		Assert.AreEqual(0, distance, "A rejected pair reports no distance.");
	}

	[TestMethod]
	public void TryCalculate_LengthsThatDifferByMoreThanTheBound_AreRejectedWithoutReading()
	{
		Assert.IsFalse(EditDistanceCalculator.TryCalculate("a", "abcdefghij", 3, StringComparison.Ordinal, out _));
		Assert.IsFalse(EditDistanceCalculator.TryCalculate("abcdefghij", "a", 3, StringComparison.Ordinal, out _));
	}

	[TestMethod]
	public void TryCalculate_MaxDistanceOfIntMaxValue_ReportsTheExactDistance()
	{
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("kitten", "sitting", int.MaxValue, StringComparison.Ordinal, out int distance));
		Assert.AreEqual(3, distance);
	}

	[TestMethod]
	public void TryCalculate_Ordinal_KeepsCaseApart() => AssertDistance(expected: 2, "Level", "lEvel");

	[TestMethod]
	public void TryCalculate_OrdinalIgnoreCase_IgnoresACaseDifferenceInEitherString()
	{
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("Level", "LEVEL", 0, StringComparison.OrdinalIgnoreCase, out int distance));
		Assert.AreEqual(0, distance);
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("LEVEL", "level", 0, StringComparison.OrdinalIgnoreCase, out _));
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("TSET", "test", 1, StringComparison.OrdinalIgnoreCase, out distance));
		Assert.AreEqual(1, distance);
	}

	[TestMethod]
	[DataRow("\U000003C2", "\U000003C3")] // final sigma and sigma
	[DataRow("\U000003C3", "\U000003A3")] // sigma and capital sigma
	[DataRow("\U000000E9", "\U000000C9")] // e acute and capital E acute
	[DataRow("\U00000436", "\U00000416")] // Cyrillic zhe and capital Zhe
	public void TryCalculate_OrdinalIgnoreCase_UnitsThatShareAnUpperCaseAreEqual(string first, string second)
	{
		Assert.IsTrue(string.Equals(first, second, StringComparison.OrdinalIgnoreCase));
		Assert.IsTrue(EditDistanceCalculator.TryCalculate(first, second, 0, StringComparison.OrdinalIgnoreCase, out _));
		Assert.IsFalse(EditDistanceCalculator.TryCalculate(first, second, 0, StringComparison.Ordinal, out _));
	}

	[TestMethod]
	[DataRow("\U0000017F", "s")] // long s
	[DataRow("\U0000017F", "S")]
	[DataRow("\U0000212A", "k")] // Kelvin sign
	[DataRow("\U00000131", "I")] // dotless i
	public void TryCalculate_OrdinalIgnoreCase_UnitsThatStringEqualsKeepsApartAreOneEditAway(string first, string second)
	{
		Assert.IsFalse(string.Equals(first, second, StringComparison.OrdinalIgnoreCase));
		Assert.IsTrue(EditDistanceCalculator.TryCalculate(first, second, 1, StringComparison.OrdinalIgnoreCase, out int distance));
		Assert.AreEqual(1, distance);
	}

	[TestMethod]
	public void TryCalculate_OrdinalIgnoreCase_SwapOfFoldedUnits_CostsOne()
	{
		Assert.IsTrue(EditDistanceCalculator.TryCalculate("\U000003C3a", "A\U000003A3", 1, StringComparison.OrdinalIgnoreCase, out int distance));
		Assert.AreEqual(1, distance);
	}

	[TestMethod]
	public void TryCalculate_CharacterOutsideTheBasicMultilingualPlane_MatchesOnlyInItsExactCase()
	{
		const string small = "\U00010428"; // Deseret small long i
		const string capital = "\U00010400"; // Deseret capital long i

		Assert.IsTrue(string.Equals(small, capital, StringComparison.OrdinalIgnoreCase));
		AssertDistance(expected: 0, small, small, StringComparison.OrdinalIgnoreCase);

		// Each half of the pair is one unit, and only the low half differs in case, so the pair is one substitution away.
		AssertDistance(expected: 1, small, capital, StringComparison.OrdinalIgnoreCase);
	}

	[TestMethod]
	public void TryCalculate_SwapOfTheHalvesOfASurrogatePair_CountsAsOneSwapOfUnits() =>
		AssertDistance(expected: 1, "\U0001F600", "\uDE00\uD83D");

	[TestMethod]
	public void TryCalculate_EveryShortStringOverASmallAlphabet_MatchesTheReferenceForEveryBound()
	{
		string[] words = [.. Words("abc", maxLength: 5)];

		foreach (string source in words)
		{
			foreach (string target in words)
			{
				int expected = ReferenceDistance(source, target);

				for (int maxDistance = 0; maxDistance <= 6; maxDistance++)
				{
					bool accepted = EditDistanceCalculator.TryCalculate(source, target, maxDistance, StringComparison.Ordinal, out int distance);
					string input = $"'{source}' to '{target}' within {maxDistance}";

					Assert.AreEqual(expected <= maxDistance, accepted, input);
					Assert.AreEqual(accepted ? expected : 0, distance, input);
				}
			}
		}
	}

	[TestMethod]
	public void TryCalculate_OrdinalIgnoreCase_EqualsOrdinalOverTheInvariantUpperCaseOfBothStrings()
	{
		// Capital and small a, sigma, final sigma and capital sigma: units that share an upper case without sharing a lower case.
		string[] words = [.. Words("aA\U000003C3\U000003C2\U000003A3", maxLength: 4)];

		foreach (string source in words)
		{
			foreach (string target in words)
			{
				int expected = ReferenceDistance(source.ToUpperInvariant(), target.ToUpperInvariant());

				Assert.IsTrue(EditDistanceCalculator.TryCalculate(source, target, 8, StringComparison.OrdinalIgnoreCase, out int distance));
				Assert.AreEqual(expected, distance, $"'{source}' to '{target}'");
			}
		}
	}

	[TestMethod]
	[DataRow(339)]
	[DataRow(340)]
	[DataRow(341)]
	[DataRow(342)]
	public void TryCalculate_StringAroundTheStackBufferLimit_MatchesTheReference(int length)
	{
		// Three integers per character of the target plus three: 340 characters fill the 1024 integers of the stack buffer, and 341 rent.
		var random = new Random(length);

		string source = RandomString(random, "abcd", length);
		char[] changed = source.ToCharArray();

		for (int index = 7; index < changed.Length - 1; index += 23)
		{
			if (index % 2 == 0)
			{
				changed[index] = 'x';
			}
			else
			{
				(changed[index], changed[index + 1]) = (changed[index + 1], changed[index]);
			}
		}

		string target = new(changed);
		int expected = ReferenceDistance(source, target);

		Assert.IsTrue(EditDistanceCalculator.TryCalculate(source, target, expected, StringComparison.Ordinal, out int distance));
		Assert.AreEqual(expected, distance);
		Assert.IsFalse(EditDistanceCalculator.TryCalculate(source, target, expected - 1, StringComparison.Ordinal, out _));
	}

	[TestMethod]
	public void TryCalculate_LongRandomStrings_MatchTheReferenceAtEveryBoundAroundTheDistance()
	{
		var random = new Random(20261123);

		for (int round = 0; round < 60; round++)
		{
			string source = RandomString(random, "abcde", random.Next(0, 40));
			string target = RandomString(random, "abcde", random.Next(0, 40));
			int expected = ReferenceDistance(source, target);

			for (int maxDistance = Math.Max(0, expected - 2); maxDistance <= expected + 2; maxDistance++)
			{
				bool accepted = EditDistanceCalculator.TryCalculate(source, target, maxDistance, StringComparison.Ordinal, out int distance);
				string input = $"'{source}' to '{target}' within {maxDistance}";

				Assert.AreEqual(expected <= maxDistance, accepted, input);
				Assert.AreEqual(accepted ? expected : 0, distance, input);
			}
		}
	}

	private static void AssertDistance(int expected, string source, string target, StringComparison comparison = StringComparison.Ordinal)
	{
		Assert.IsTrue(EditDistanceCalculator.TryCalculate(source, target, expected, comparison, out int distance), $"'{source}' to '{target}'");
		Assert.AreEqual(expected, distance, $"'{source}' to '{target}'");

		Assert.IsTrue(EditDistanceCalculator.TryCalculate(target, source, expected, comparison, out distance), $"'{target}' to '{source}'");
		Assert.AreEqual(expected, distance, $"'{target}' to '{source}'");

		if (expected > 0)
			Assert.IsFalse(EditDistanceCalculator.TryCalculate(source, target, expected - 1, comparison, out _), $"'{source}' to '{target}' below");
	}

	// The optimal string alignment distance from the full table, with no bound and no early stop.
	private static int ReferenceDistance(string source, string target)
	{
		int[,] table = new int[source.Length + 1, target.Length + 1];

		for (int row = 0; row <= source.Length; row++)
			table[row, 0] = row;

		for (int column = 0; column <= target.Length; column++)
			table[0, column] = column;

		for (int row = 1; row <= source.Length; row++)
		{
			for (int column = 1; column <= target.Length; column++)
			{
				int cost = source[row - 1] == target[column - 1] ? 0 : 1;

				int value = Math.Min(Math.Min(table[row - 1, column] + 1, table[row, column - 1] + 1), table[row - 1, column - 1] + cost);

				if (row > 1 && column > 1 && source[row - 1] == target[column - 2] && source[row - 2] == target[column - 1])
					value = Math.Min(value, table[row - 2, column - 2] + 1);

				table[row, column] = value;
			}
		}

		return table[source.Length, target.Length];
	}

	private static IEnumerable<string> Words(string alphabet, int maxLength)
	{
		yield return "";

		var previous = new List<string> { "" };

		for (int length = 1; length <= maxLength; length++)
		{
			var next = new List<string>();

			foreach (string prefix in previous)
			{
				foreach (char character in alphabet)
				{
					string word = prefix + character;

					next.Add(word);
					yield return word;
				}
			}

			previous = next;
		}
	}

	private static string RandomString(Random random, string alphabet, int length)
	{
		char[] characters = new char[length];

		for (int index = 0; index < length; index++)
			characters[index] = alphabet[random.Next(alphabet.Length)];

		return new string(characters);
	}
}

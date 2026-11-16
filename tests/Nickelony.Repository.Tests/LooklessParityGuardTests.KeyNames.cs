using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A key is <c>{Owner}{Element}{Property}{State}</c>: the property is the last word that is no state, the states come
/// after it and nothing else does, no state stands before the property, and one word names one concept. The design note
/// of the lookless controls owns the property words, the state words and the table of words, and the guard reads
/// them from section 5.3 of that note.
/// </summary>
/// <remarks>
/// <c>Error</c> and <c>Warning</c> are a state after the property and a kind before it, so they are allowed
/// in both places. <c>CurrentLine</c> is an element that contains the state word <c>Current</c>. The owner is the type
/// name without a trailing <c>Base</c>, so the word <c>Base</c> is no key word.
/// </remarks>
public sealed partial class LooklessParityGuardTests
{
	private static readonly Regex s_pascalWord = PascalWord();

	private static readonly Regex s_synonymRow = SynonymRow();

	// A word that is both a kind of the element and a state of it.
	private static readonly string[] s_kindAndStateWords = ["Error", "Warning"];

	// An element whose name contains a state word.
	private static readonly string[] s_elementsWithAStateWord = ["CurrentLine"];

	[TestMethod]
	public void EveryKeyEndsInAPropertyWordAndItsStates_AndNoStateStandsBeforeThePropertyOrAnOldWordStandsAnywhere()
	{
		(List<string[]> properties, HashSet<string> states, Dictionary<string, string> never) = ReadKeyVocabulary();

		List<string> violations = [];
		int keys = 0;

		foreach (LooklessPackage package in Packages().Where(package => package.Holder is not null))
		{
			foreach ((string key, string owner) in KeysOf(package.Holder!))
			{
				string prefix = OwnerPrefix(owner);

				if (!key.StartsWith(prefix, StringComparison.Ordinal))
					continue;

				keys++;

				string[] words = [.. s_pascalWord.Matches(key[prefix.Length..]).Select(match => match.Value)];

				int end = words.Length;

				while (end > 0 && states.Contains(words[end - 1]))
					end--;

				string[]? property = properties.FirstOrDefault(candidate => EndsWith(words, end, candidate));

				if (property is null)
				{
					string tail = end > 0 ? words[end - 1] : "(nothing)";

					violations.Add(
						$"{package.Name}: {key} ends in '{tail}' before its states, which is no property word, so a kind stands after the property or a state is unknown."
					);

					continue;
				}

				string[] element = [.. words.Take(end - property.Length)];
				string joinedElement = string.Concat(element);

				foreach (string allowed in s_elementsWithAStateWord)
					joinedElement = joinedElement.Replace(allowed, string.Empty, StringComparison.Ordinal);

				foreach (string state in element.Where(word => states.Contains(word) && !s_kindAndStateWords.Contains(word)))
				{
					if (joinedElement.Contains(state, StringComparison.Ordinal))
						violations.Add($"{package.Name}: {key} puts the state '{state}' before the property, and a state is the last word.");
				}

				foreach ((string use, string word) in never)
				{
					if (ContainsWords(words, [.. s_pascalWord.Matches(word).Select(match => match.Value)]))
						violations.Add($"{package.Name}: {key} says '{word}', and the word for this concept is '{use}'.");
				}

				if (words.Contains("Base"))
					violations.Add($"{package.Name}: {key} says 'Base', which the owner '{owner}' leaves out of its keys.");
			}
		}

		Assert.IsGreaterThan(0, keys, "No key was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("Key names", violations));
	}

	// The part of a type name that starts its keys: the name without a trailing Base.
	private static string OwnerPrefix(string owner) => owner.EndsWith("Base", StringComparison.Ordinal) ? owner[..^"Base".Length] : owner;

	private static bool EndsWith(string[] words, int end, string[] suffix)
	{
		if (suffix.Length > end)
			return false;

		for (int i = 0; i < suffix.Length; i++)
		{
			if (words[end - suffix.Length + i] != suffix[i])
				return false;
		}

		return true;
	}

	private static bool ContainsWords(string[] words, string[] sequence)
	{
		for (int start = 0; start + sequence.Length <= words.Length; start++)
		{
			if (EndsWith(words, start + sequence.Length, sequence))
				return true;
		}

		return false;
	}

	// The property words, the state words and the table of old words from section 5.3 of the design note, longest property first.
	private static (List<string[]> Properties, HashSet<string> States, Dictionary<string, string> Never) ReadKeyVocabulary()
	{
		string note = File.ReadAllText(RepositoryPaths.Below("docs", "LooklessControlsShapeDesign.md")).Replace("\r\n", "\n", StringComparison.Ordinal);

		int start = note.IndexOf("### 5.3 Resource keys", StringComparison.Ordinal);
		int end = note.IndexOf("### 5.4 ", start, StringComparison.Ordinal);

		Assert.IsTrue(start >= 0 && end > start, "The design note has no section 5.3 on resource keys, so the guard reads no vocabulary.");

		string section = note[start..end];

		List<string[]> properties =
		[
			.. WordsOfBullet(section, "- `{Property}`")
				.Select(word => (string[])[.. s_pascalWord.Matches(word).Select(match => match.Value)])
				.OrderByDescending(words => words.Length),
		];

		HashSet<string> states = [.. WordsOfBullet(section, "- `{State}`")];

		Dictionary<string, string> never = [];

		foreach (Match row in s_synonymRow.Matches(section))
			never[row.Groups["use"].Value] = row.Groups["never"].Value;

		Assert.IsNotEmpty(properties, "Section 5.3 names no property word.");
		Assert.IsNotEmpty(states, "Section 5.3 names no state word.");
		Assert.IsNotEmpty(never, "Section 5.3 holds no table of words.");

		return (properties, states, never);
	}

	// The words in backticks of the first sentence of a bullet, without the placeholders in braces.
	private static IEnumerable<string> WordsOfBullet(string section, string opening)
	{
		int start = section.IndexOf(opening, StringComparison.Ordinal);

		Assert.IsGreaterThanOrEqualTo(0, start, $"Section 5.3 has no bullet that opens with {opening}.");

		int dot = section.IndexOf(".\n", start, StringComparison.Ordinal);
		int space = section.IndexOf(". ", start, StringComparison.Ordinal);

		int stop =
			dot < 0 ? space
			: space < 0 ? dot
			: Math.Min(dot, space);

		string sentence = section[(start + opening.Length)..stop];

		return BacktickedWord().Matches(sentence).Select(match => match.Groups["word"].Value);
	}

	[GeneratedRegex("[A-Z][a-z0-9]*", RegexOptions.Compiled)]
	private static partial Regex PascalWord();

	[GeneratedRegex(@"^\| `(?<use>\w+)` \| `(?<never>\w+)` \|\s*$", RegexOptions.Multiline | RegexOptions.Compiled)]
	private static partial Regex SynonymRow();

	[GeneratedRegex(@"`(?<word>[A-Za-z0-9]+)`")]
	private static partial Regex BacktickedWord();
}

using System.Text;

namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Generates URIs and policies from a fixed seed and checks that equality, hash code and order agree for every pair,
/// and that the result matches a folder-by-folder walk that shares no code with the comparer.
/// </summary>
[TestClass]
public sealed class DocumentUriComparerTests
{
	private const int PolicyCount = 24;
	private const int UriCount = 60;
	private const int TripleCount = 3000;

	private static readonly string s_root = Path.GetFullPath(Path.GetPathRoot(Path.GetTempPath())!);

	private static readonly string[] s_names = ["src", "lib", "data", "wsl", "docs", "café", "a.cs"];

	private static readonly string[] s_opaque =
	[
		"untitled:Untitled-1",
		"untitled:untitled-1",
		"untitled:Untitled-2",
		"git:/repo/A.cs?%7b%22ref%22%7d",
		"git:/repo/A.cs?%7B%22ref%22%7D",
		"git:/repo/a.cs?%7B%22ref%22%7D",
		"inmemory://model/1",
		"inmemory://Model/1",
	];

	[TestMethod]
	[DataRow(20261110)]
	[DataRow(1)]
	[DataRow(7919)]
	public void EqualityHashCodeAndOrder_AgreeForEveryPairOfUrisUnderEveryPolicy(int seed)
	{
		Random random = new(seed);
		DocumentUri[] uris = GenerateUris(random);

		for (int policyIndex = 0; policyIndex < PolicyCount; policyIndex++)
		{
			DocumentIdentityPolicy policy = GeneratePolicy(random);
			DocumentUriComparer comparer = policy.Comparer;
			string description = Describe(policy);

			foreach (DocumentUri first in uris)
			{
				Assert.IsTrue(comparer.Equals(first, first), description);
				Assert.AreEqual(0, comparer.Compare(first, first), description);

				foreach (DocumentUri second in uris)
				{
					bool equal = comparer.Equals(first, second);
					int order = comparer.Compare(first, second);

					string context = $"{description} | {first} | {second}";

					Assert.AreEqual(equal, comparer.Equals(second, first), context);
					Assert.AreEqual(equal, order == 0, context);
					Assert.AreEqual(Math.Sign(order), -Math.Sign(comparer.Compare(second, first)), context);

					if (equal)
						Assert.AreEqual(comparer.GetHashCode(first), comparer.GetHashCode(second), context);
				}
			}
		}
	}

	[TestMethod]
	[DataRow(20261110)]
	[DataRow(1)]
	[DataRow(7919)]
	public void EqualityAndOrder_AreTransitive_AndSortingGroupsEveryDocument(int seed)
	{
		Random random = new(seed);
		DocumentUri[] uris = GenerateUris(random);

		for (int policyIndex = 0; policyIndex < PolicyCount; policyIndex++)
		{
			DocumentIdentityPolicy policy = GeneratePolicy(random);
			DocumentUriComparer comparer = policy.Comparer;
			string description = Describe(policy);

			for (int triple = 0; triple < TripleCount; triple++)
			{
				DocumentUri a = uris[random.Next(uris.Length)];
				DocumentUri b = uris[random.Next(uris.Length)];
				DocumentUri c = uris[random.Next(uris.Length)];

				string context = $"{description} | {a} | {b} | {c}";

				if (comparer.Equals(a, b) && comparer.Equals(b, c))
					Assert.IsTrue(comparer.Equals(a, c), context);

				if (comparer.Compare(a, b) <= 0 && comparer.Compare(b, c) <= 0)
					Assert.IsLessThanOrEqualTo(0, comparer.Compare(a, c), context);
			}

			// Documents that compare equal sort into one run, so the runs match the classes a hash set builds.
			DocumentUri[] sorted = [.. uris.Order(comparer)];
			int runs = 1;

			for (int i = 1; i < sorted.Length; i++)
			{
				if (!comparer.Equals(sorted[i - 1], sorted[i]))
					runs++;
			}

			Assert.HasCount(runs, new HashSet<DocumentUri>(uris, comparer), description);
		}
	}

	[TestMethod]
	[DataRow(20261110)]
	[DataRow(1)]
	[DataRow(7919)]
	public void Equality_MatchesAFolderByFolderWalkOfTheDeclaredVolumes(int seed)
	{
		Random random = new(seed);
		DocumentUri[] uris = GenerateUris(random);

		for (int policyIndex = 0; policyIndex < PolicyCount; policyIndex++)
		{
			DocumentIdentityPolicy policy = GeneratePolicy(random);
			string description = Describe(policy);

			foreach (DocumentUri first in uris)
			{
				foreach (DocumentUri second in uris)
					Assert.AreEqual(WalkEquals(policy, first, second), policy.Comparer.Equals(first, second), $"{description} | {first} | {second}");
			}
		}
	}

	[TestMethod]
	[DataRow(20261110)]
	[DataRow(1)]
	[DataRow(7919)]
	public void Containment_MatchesAFolderByFolderWalkOfTheDeclaredVolumes_AndTheRelativePathNamesTheSameDocument(int seed)
	{
		Random random = new(seed);

		string[] paths = [.. GenerateUris(random).Select(uri => uri.LocalPath).OfType<string>()];
		string[] directories = [.. paths.SelectMany(Ancestors).Distinct(StringComparer.Ordinal)];

		int contained = 0;

		for (int policyIndex = 0; policyIndex < PolicyCount; policyIndex++)
		{
			DocumentIdentityPolicy policy = GeneratePolicy(random);
			string description = Describe(policy);

			foreach (string directory in directories)
			{
				foreach (string path in paths)
				{
					string context = $"{description} | {directory} | {path}";
					bool expected = WalkContains(policy, directory, path);

					Assert.AreEqual(expected, policy.Comparer.IsFolderOrDescendant(path, directory), context);
					Assert.AreEqual(expected, policy.Comparer.TryGetRelativePath(path, directory, out string relativePath), context);

					if (!expected)
					{
						Assert.AreEqual(string.Empty, relativePath, context);
						continue;
					}

					contained++;

					// The directory and the part below it name the path again, in whatever case the volumes treat as the same.
					var rebuilt = DocumentUri.FromLocalPath(relativePath.Length == 0 ? directory : Path.Combine(directory, relativePath));
					Assert.IsTrue(policy.Comparer.Equals(rebuilt, DocumentUri.FromLocalPath(path)), context);
				}
			}
		}

		Assert.IsGreaterThan(200, contained, "The generated paths must lie below the generated directories, or the comparisons above prove little.");
	}

	[TestMethod]
	public void TheGeneratedUris_ContainDocumentsThatDifferOnlyInCase()
	{
		Random random = new(20261110);
		DocumentUri[] uris = GenerateUris(random);

		DocumentUriComparer insensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive }.Comparer;
		DocumentUriComparer sensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive }.Comparer;

		int foldedTogether = 0;

		foreach (DocumentUri first in uris)
		{
			foreach (DocumentUri second in uris)
			{
				if (!ReferenceEquals(first, second) && insensitive.Equals(first, second) && !sensitive.Equals(first, second))
					foldedTogether++;
			}
		}

		Assert.IsGreaterThan(20, foldedTogether, "The generated set must contain case variants, or the comparisons above prove little.");
	}

	private static DocumentUri[] GenerateUris(Random random)
	{
		List<DocumentUri> uris = [];

		foreach (string text in s_opaque)
		{
			Assert.IsTrue(DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? opaque));
			uris.Add(opaque);
		}

		while (uris.Count < UriCount)
		{
			string path = Path.Combine(s_root, "Work", Path.Combine(GenerateSegments(random, random.Next(1, 5))));
			var uri = DocumentUri.FromLocalPath(path);

			// A URI read back from its own text is another instance of the same document.
			Assert.IsTrue(DocumentUri.TryParse(uri.ToString(), FileUriAuthorityPolicy.LocalOnly, out DocumentUri? reparsed));
			uris.Add(random.Next(2) == 0 ? uri : reparsed);
		}

		return [.. uris];
	}

	private static DocumentIdentityPolicy GeneratePolicy(Random random)
	{
		Dictionary<string, LocalPathComparisonPolicy> volumes = new(StringComparer.Ordinal);
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

		for (int volume = random.Next(0, 4); volume > 0; volume--)
		{
			string root = Path.Combine(s_root, "Work", Path.Combine(GenerateSegments(random, random.Next(1, 4))));

			if (seen.Add(root))
				volumes[root] = random.Next(2) == 0 ? LocalPathComparisonPolicy.CaseInsensitive : LocalPathComparisonPolicy.CaseSensitive;
		}

		return new DocumentIdentityPolicy
		{
			DefaultPathComparison = random.Next(2) == 0 ? LocalPathComparisonPolicy.CaseInsensitive : LocalPathComparisonPolicy.CaseSensitive,
			VolumePathComparisons = volumes,
		};
	}

	private static string[] GenerateSegments(Random random, int count)
	{
		string[] segments = new string[count];

		for (int i = 0; i < count; i++)
			segments[i] = Respell(s_names[random.Next(s_names.Length)], random);

		return segments;
	}

	private static string Respell(string name, Random random)
	{
		switch (random.Next(4))
		{
			case 0:
				return name;

			case 1:
				return name.ToUpperInvariant();

			case 2:
				return char.ToUpperInvariant(name[0]) + name[1..];

			default:
				StringBuilder builder = new(name.Length);

				foreach (char character in name)
					builder.Append(random.Next(2) == 0 ? char.ToUpperInvariant(character) : char.ToLowerInvariant(character));

				return builder.ToString();
		}
	}

	private static string Describe(DocumentIdentityPolicy policy)
	{
		IEnumerable<string> volumes = policy.VolumePathComparisons.Select(volume => $"{volume.Key}={(volume.Value.IgnoreCase ? "ci" : "cs")}");
		return $"default={(policy.DefaultPathComparison.IgnoreCase ? "ci" : "cs")} volumes=[{string.Join("; ", volumes)}]";
	}

	// The reference for a file: walk both paths folder by folder. The case rule of each folder name is the rule of the folder that holds it, and
	// a folder that is the root of a declared volume switches the rule for what lies below it. A volume root matches the folders consumed so far
	// under the same rules, which is the definition the comparer implements with a prefix tree.
	private static bool WalkEquals(DocumentIdentityPolicy policy, DocumentUri first, DocumentUri second)
	{
		if (first.LocalPath is not { } firstPath || second.LocalPath is not { } secondPath)
		{
			return first.LocalPath is null
				&& second.LocalPath is null
				&& string.Equals(first.ToString(), second.ToString(), StringComparison.Ordinal);
		}

		string[] firstFolders = Folders(firstPath);
		string[] secondFolders = Folders(secondPath);

		return firstFolders.Length == secondFolders.Length && WalkFoldersEqual(policy, firstFolders, secondFolders);
	}

	private static bool WalkFoldersEqual(DocumentIdentityPolicy policy, string[] firstFolders, string[] secondFolders)
	{
		(string[] Folders, LocalPathComparisonPolicy Rule)[] volumes = [.. policy.VolumePathComparisons.Select(volume => (Folders(volume.Key), volume.Value))];
		List<StringComparison> comparisons = [];
		StringComparison current = policy.DefaultPathComparison.Comparison;

		for (int i = 0; i < firstFolders.Length; i++)
		{
			comparisons.Add(current);

			if (!string.Equals(firstFolders[i], secondFolders[i], current))
				return false;

			foreach ((string[] rootFolders, LocalPathComparisonPolicy rule) in volumes)
			{
				if (
					rootFolders.Length == i + 1
					&& rootFolders.Select((folder, index) => string.Equals(folder, firstFolders[index], comparisons[index])).All(matches => matches)
				)
				{
					current = rule.Comparison;
				}
			}
		}

		return true;
	}

	private static IEnumerable<string> Ancestors(string path)
	{
		for (string? directory = path; directory is not null; directory = Path.GetDirectoryName(directory))
			yield return directory;
	}

	// The reference for containment: the folders of the directory are a prefix of the folders of the path, and each pair of folders is equal
	// under the rule in force at that depth, which the walk of equality decides.
	private static bool WalkContains(DocumentIdentityPolicy policy, string directory, string path)
	{
		string[] directoryFolders = Folders(directory);
		string[] pathFolders = Folders(path);

		return directoryFolders.Length <= pathFolders.Length && WalkFoldersEqual(policy, directoryFolders, pathFolders[..directoryFolders.Length]);
	}

	private static string[] Folders(string path)
	{
		string root = Path.GetPathRoot(path)!;
		return [root, .. path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)];
	}
}

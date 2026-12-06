namespace Nickelony.Toolkit.LocalPaths.Tests;

[TestClass]
public sealed class DocumentIdentityPolicyTests
{
	private static readonly string s_root = Path.GetFullPath(Path.GetPathRoot(Path.GetTempPath())!);
	private static readonly string s_work = Path.Combine(s_root, "Work");

	private static readonly LocalPathComparisonPolicy s_insensitive = LocalPathComparisonPolicy.CaseInsensitive;
	private static readonly LocalPathComparisonPolicy s_sensitive = LocalPathComparisonPolicy.CaseSensitive;

	[TestMethod]
	public void NewPolicy_IsThePlatformRuleWithoutVolumes()
	{
		DocumentIdentityPolicy policy = new();

		Assert.AreEqual(LocalPathComparisonPolicy.ForCurrentPlatform, policy.DefaultPathComparison);
		Assert.IsEmpty(policy.VolumePathComparisons);

		DocumentUriComparer comparer = policy.Comparer;

		Assert.AreSame(comparer, policy.Comparer);
	}

	[TestMethod]
	public void DefaultPathComparison_DecidesTheCaseOfEveryFileOutsideAVolume()
	{
		DocumentUri lower = Doc("src", "a.cs");
		DocumentUri upper = Doc("SRC", "A.CS");

		Assert.IsTrue(Comparer(s_insensitive).Equals(lower, upper));
		Assert.IsFalse(Comparer(s_sensitive).Equals(lower, upper));
		Assert.AreEqual(0, Comparer(s_insensitive).Compare(lower, upper));
		Assert.AreNotEqual(0, Comparer(s_sensitive).Compare(lower, upper));
	}

	[TestMethod]
	public void EveryNonFileScheme_ComparesOrdinallyWhateverTheDefaultPathComparisonIs()
	{
		DocumentUri first = Parse("untitled:Untitled-1");
		DocumentUri second = Parse("untitled:untitled-1");
		DocumentUri escaped = Parse("git:/a%2fb/C");
		DocumentUri normalized = Parse("GIT:/a%2Fb/C");

		DocumentUriComparer comparer = Comparer(s_insensitive);

		Assert.IsFalse(comparer.Equals(first, second));
		Assert.IsTrue(comparer.Equals(escaped, normalized));
		Assert.AreEqual(comparer.GetHashCode(escaped), comparer.GetHashCode(normalized));
	}

	[TestMethod]
	public void AFileUriAndAnOpaqueUri_AreNeverTheSameDocument()
	{
		DocumentUri file = Doc("a.cs");
		DocumentUri opaque = Parse("untitled:" + Uri.EscapeDataString(file.LocalPath!));

		Assert.IsFalse(Comparer(s_insensitive).Equals(file, opaque));
		Assert.IsFalse(Comparer(s_sensitive).Equals(opaque, file));
		Assert.AreNotEqual(0, Comparer(s_insensitive).Compare(file, opaque));
	}

	[TestMethod]
	public void ACaseSensitiveVolume_BelowACaseInsensitiveDefault_SplitsOnlyThePathsBelowItsRoot()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Path.Combine(s_work, "wsl"), s_sensitive));

		// The default region resolves the name of the root, so any spelling of it enters the volume.
		Assert.IsTrue(comparer.Equals(Doc("Work", "wsl", "Foo"), Doc("work", "WSL", "Foo")));
		Assert.IsTrue(comparer.Equals(Doc("Work", "wsl"), Doc("WORK", "WSL")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "wsl", "Foo"), Doc("Work", "wsl", "foo")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "WSL", "Foo"), Doc("work", "wsl", "foo")));
		Assert.IsTrue(comparer.Equals(Doc("Work", "other", "Foo"), Doc("WORK", "OTHER", "foo")));
	}

	[TestMethod]
	public void ACaseInsensitiveVolume_BelowACaseSensitiveDefault_IsFoundOnlyBySpellingItsRootExactly()
	{
		DocumentUriComparer comparer = Comparer(s_sensitive, (Path.Combine(s_work, "win"), s_insensitive));

		Assert.IsTrue(comparer.Equals(Doc("Work", "win", "Foo"), Doc("Work", "win", "FOO")));

		// The default region is case-sensitive, so Work/WIN is another folder and sits outside the volume.
		Assert.IsFalse(comparer.Equals(Doc("Work", "WIN", "Foo"), Doc("Work", "win", "Foo")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "WIN", "Foo"), Doc("Work", "WIN", "foo")));
	}

	[TestMethod]
	public void ANestedVolume_TakesTheRuleOfTheInnermostVolumeThatContainsIt()
	{
		DocumentUriComparer comparer = Comparer(
			s_insensitive,
			(Path.Combine(s_work, "cs"), s_sensitive),
			(Path.Combine(s_work, "cs", "ci"), s_insensitive)
		);

		// cs is found by the default rule and ci by the rule of cs.
		Assert.IsTrue(comparer.Equals(Doc("work", "CS", "ci", "Foo"), Doc("Work", "cs", "ci", "FOO")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "cs", "CI", "foo"), Doc("Work", "cs", "ci", "foo")));
		Assert.IsTrue(comparer.Equals(Doc("Work", "cs", "CI", "foo"), Doc("work", "CS", "CI", "foo")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "cs", "Foo"), Doc("Work", "cs", "foo")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "cs", "ci", "x"), Doc("Work", "cs", "Ci", "x")));
	}

	[TestMethod]
	public void AVolumeAtTheRootOfTheFileSystem_CoversEveryPath()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (s_root, s_sensitive));

		Assert.IsFalse(comparer.Equals(Doc("Work", "a.cs"), Doc("work", "a.cs")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "a.cs"), Doc("Work", "A.cs")));
	}

	[TestMethod]
	public void ASiblingThatSharesTheNamePrefixOfARoot_IsNotInsideTheVolume()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Path.Combine(s_work, "wsl"), s_sensitive));

		Assert.IsTrue(comparer.Equals(Doc("Work", "wslx", "Foo"), Doc("work", "WSLX", "foo")));
		Assert.IsFalse(comparer.Equals(Doc("Work", "wsl", "Foo"), Doc("Work", "wsl", "foo")));
	}

	[TestMethod]
	public void APathThatIsOnlyAPrefixOfARoot_IsNotInsideTheVolume()
	{
		DocumentUriComparer comparer = Comparer(s_sensitive, (Path.Combine(s_work, "winner"), s_insensitive));

		Assert.IsFalse(comparer.Equals(Doc("Work", "win"), Doc("Work", "WIN")));
		Assert.IsTrue(comparer.Equals(Doc("Work", "winner", "A"), Doc("Work", "winner", "a")));
	}

	[TestMethod]
	public void TheOrderOfTheDeclaredRoots_DoesNotChangeTheResult()
	{
		(string, LocalPathComparisonPolicy)[] volumes =
		[
			(Path.Combine(s_work, "cs"), s_sensitive),
			(Path.Combine(s_work, "cs", "ci"), s_insensitive),
			(Path.Combine(s_work, "other"), s_sensitive),
		];

		DocumentUriComparer forward = Comparer(s_insensitive, volumes);
		DocumentUriComparer backward = Comparer(s_insensitive, [.. volumes.Reverse()]);

		DocumentUri[] uris =
		[
			Doc("work", "CS", "ci", "Foo"),
			Doc("Work", "cs", "CI", "foo"),
			Doc("Work", "OTHER", "x"),
			Doc("Work", "other", "X"),
			Doc("Work", "Free", "x"),
		];

		foreach (DocumentUri first in uris)
		{
			foreach (DocumentUri second in uris)
			{
				Assert.AreEqual(forward.Equals(first, second), backward.Equals(first, second));
				Assert.AreEqual(Math.Sign(forward.Compare(first, second)), Math.Sign(backward.Compare(first, second)));
			}
		}
	}

	[TestMethod]
	public void Compare_IsZeroExactlyWhenTheUrisAreEqual_AndSortsNullFirst()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Path.Combine(s_work, "cs"), s_sensitive));

		DocumentUri[] unsorted =
		[
			Doc("Work", "z"),
			Parse("untitled:b"),
			Doc("Work", "cs", "B"),
			Doc("WORK", "Z"),
			Parse("untitled:a"),
			Doc("Work", "cs", "b"),
		];

		DocumentUri[] sorted = [.. unsorted.Order(comparer)];

		for (int i = 1; i < sorted.Length; i++)
			Assert.AreEqual(comparer.Equals(sorted[i - 1], sorted[i]), comparer.Compare(sorted[i - 1], sorted[i]) == 0);

		Assert.HasCount(5, new HashSet<DocumentUri>(sorted, comparer));
		Assert.IsLessThan(0, comparer.Compare(null, sorted[0]));
		Assert.IsGreaterThan(0, comparer.Compare(sorted[0], null));
		Assert.AreEqual(0, comparer.Compare(null, null));
		Assert.IsTrue(comparer.Equals(null, null));
		Assert.IsFalse(comparer.Equals(null, sorted[0]));
		Assert.ThrowsExactly<ArgumentNullException>(() => comparer.GetHashCode(null!));
	}

	[TestMethod]
	public void VolumePathComparisons_AreCopiedAndNormalized()
	{
		Dictionary<string, LocalPathComparisonPolicy> declared = new()
		{
			[Path.Combine(path1: s_work, path2: "sub", path3: "..", path4: "wsl")] = s_sensitive,
		};

		DocumentIdentityPolicy policy = new() { DefaultPathComparison = s_insensitive, VolumePathComparisons = declared };
		declared.Clear();

		Assert.HasCount(1, policy.VolumePathComparisons);
		Assert.AreEqual(s_sensitive, policy.VolumePathComparisons[Path.Combine(s_work, "wsl")]);
		Assert.IsFalse(policy.Comparer.Equals(Doc("Work", "wsl", "A"), Doc("Work", "wsl", "a")));
	}

	[TestMethod]
	public void VolumePathComparisons_WithARelativeRootOrADuplicateByCase_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentIdentityPolicy { VolumePathComparisons = null! });

		Assert.ThrowsExactly<ArgumentException>(() =>
			new DocumentIdentityPolicy
			{
				VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [Path.Combine("relative", "wsl")] = s_sensitive },
			}
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new DocumentIdentityPolicy { VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [string.Empty] = s_sensitive } }
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new DocumentIdentityPolicy
			{
				VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy>
				{
					[Path.Combine(s_work, "wsl")] = s_sensitive,
					[Path.Combine(s_work, "WSL", "")] = s_insensitive,
				},
			}
		);
	}

	[TestMethod]
	public void WithExpression_RebuildsTheComparerForTheNewRule()
	{
		DocumentIdentityPolicy insensitive = new() { DefaultPathComparison = s_insensitive };
		DocumentIdentityPolicy sensitive = insensitive with { DefaultPathComparison = s_sensitive };

		DocumentIdentityPolicy withVolume = insensitive with
		{
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [s_work] = s_sensitive },
		};

		Assert.IsTrue(insensitive.Comparer.Equals(Doc("a.cs"), Doc("A.CS")));
		Assert.IsFalse(sensitive.Comparer.Equals(Doc("a.cs"), Doc("A.CS")));

		// The volume covers Work, so the file at the root of the file system keeps the default rule.
		Assert.IsTrue(withVolume.Comparer.Equals(Doc("a.cs"), Doc("A.CS")));
		Assert.IsFalse(withVolume.Comparer.Equals(Doc("Work", "a.cs"), Doc("Work", "A.CS")));
		Assert.AreNotSame(insensitive.Comparer, sensitive.Comparer);
	}

	[TestMethod]
	public void Equality_ComparesTheVolumesByContent()
	{
		DocumentIdentityPolicy first = Policy(s_insensitive, (Path.Combine(s_work, "a"), s_sensitive), (Path.Combine(s_work, "b"), s_insensitive));

		DocumentIdentityPolicy reordered = Policy(
			s_insensitive,
			(Path.Combine(s_work, "b"), s_insensitive),
			(Path.Combine(s_work, "a"), s_sensitive)
		);

		DocumentIdentityPolicy otherRule = Policy(
			s_insensitive,
			(Path.Combine(s_work, "a"), s_insensitive),
			(Path.Combine(s_work, "b"), s_insensitive)
		);

		DocumentIdentityPolicy otherDefault = Policy(
			s_sensitive,
			(Path.Combine(s_work, "a"), s_sensitive),
			(Path.Combine(s_work, "b"), s_insensitive)
		);

		DocumentIdentityPolicy fewer = Policy(s_insensitive, (Path.Combine(s_work, "a"), s_sensitive));

		Assert.AreEqual(first, reordered);
		Assert.AreEqual(first.GetHashCode(), reordered.GetHashCode());
		Assert.IsTrue(first == reordered);
		Assert.AreNotEqual(first, otherRule);
		Assert.AreNotEqual(first, otherDefault);
		Assert.AreNotEqual(first, fewer);
		Assert.AreNotEqual(new DocumentIdentityPolicy(), fewer);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TheLocalPathsGuideExample_NamesOneDocumentForTheServerAndTheHost()
	{
		DocumentIdentityPolicy identityPolicy = new()
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [@"C:\wsl"] = LocalPathComparisonPolicy.CaseSensitive },
		};

		Assert.IsTrue(DocumentUri.TryParse("file:///c%3A/wsl/Src/A.cs", FileUriAuthorityPolicy.LocalOnly, out DocumentUri? fromServer));

		var fromHost = DocumentUri.FromLocalPath(@"C:\WSL\Src\A.cs");
		var unsaved = DocumentUri.Untitled("Untitled-1");

		var titles = new Dictionary<DocumentUri, string>(identityPolicy.Comparer) { [unsaved] = "Scratch" };

		Assert.IsTrue(identityPolicy.Comparer.Equals(fromServer, fromHost));
		Assert.IsTrue(identityPolicy.Comparer.Equals(DocumentUri.FromLocalPath(@"C:\WSL"), DocumentUri.FromLocalPath(@"c:\wsl")));
		Assert.IsFalse(identityPolicy.Comparer.Equals(DocumentUri.FromLocalPath(@"C:\wsl\Src\A.cs"), DocumentUri.FromLocalPath(@"C:\wsl\src\a.cs")));
		Assert.AreEqual("untitled:Untitled-1", unsaved.ToString());
		Assert.AreEqual("untitled:My%20file", DocumentUri.Untitled("My file").ToString());
		Assert.AreEqual("Scratch", titles[DocumentUri.Untitled("Untitled-1")]);

		DocumentUriComparer comparer = identityPolicy.Comparer;

		Assert.IsTrue(comparer.IsFolderOrDescendant(@"C:\wsl\Src\A.cs", @"C:\WSL"));
		Assert.IsTrue(comparer.IsFolderOrDescendant(@"C:\wsl\Src\A.cs", @"C:\WSL\Src"));
		Assert.IsFalse(comparer.IsFolderOrDescendant(@"C:\wsl\SRC\A.cs", @"C:\wsl\Src"));
	}

	[TestMethod]
	public void GetIdentityKey_TwoSpellingsTheRuleTreatsAsOne_GiveOneKey()
	{
		DocumentUri lower = Doc("src", "a.cs");
		DocumentUri upper = Doc("SRC", "A.CS");

		Assert.AreEqual(Policy(s_insensitive).GetIdentityKey(lower), Policy(s_insensitive).GetIdentityKey(upper));
		Assert.AreNotEqual(Policy(s_sensitive).GetIdentityKey(lower), Policy(s_sensitive).GetIdentityKey(upper));
	}

	[TestMethod]
	public void GetIdentityKey_ACaseSensitiveVolumeInACaseInsensitiveDefault_KeepsItsSpellingsApart()
	{
		DocumentIdentityPolicy policy = Policy(s_insensitive, (Path.Combine(s_work, "wsl"), s_sensitive));

		Assert.AreEqual(policy.GetIdentityKey(Doc("Work", "other", "Foo")), policy.GetIdentityKey(Doc("WORK", "OTHER", "foo")));
		Assert.AreNotEqual(policy.GetIdentityKey(Doc("Work", "wsl", "Foo")), policy.GetIdentityKey(Doc("Work", "wsl", "foo")));
	}

	[TestMethod]
	public void GetIdentityKey_AnotherScheme_KeysItsOrdinalText()
	{
		DocumentUri first = Parse("untitled:Untitled-1");
		DocumentUri second = Parse("untitled:untitled-1");

		DocumentIdentityPolicy policy = Policy(s_insensitive);

		Assert.AreEqual(first.ToString(), policy.GetIdentityKey(first));
		Assert.AreNotEqual(policy.GetIdentityKey(first), policy.GetIdentityKey(second));
	}

	[TestMethod]
	public void GetIdentityKey_IsTheKeyOfTheComparer_AndAFileKeyNeverEqualsAnotherSchemeKey()
	{
		DocumentIdentityPolicy policy = Policy(s_insensitive, (Path.Combine(s_work, "wsl"), s_sensitive));

		DocumentUri[] uris = [Doc("src", "a.cs"), Doc("SRC", "A.CS"), Doc("Work", "wsl", "a"), Doc("Work", "wsl", "A"), Parse("untitled:a")];

		foreach (DocumentUri first in uris)
		{
			foreach (DocumentUri second in uris)
				Assert.AreEqual(policy.Comparer.Equals(first, second), policy.GetIdentityKey(first) == policy.GetIdentityKey(second));
		}

		Assert.AreNotEqual(policy.GetIdentityKey(Doc("a.cs")), policy.GetIdentityKey(Parse("untitled:" + Uri.EscapeDataString(Doc("a.cs").LocalPath!))));
	}

	[TestMethod]
	public void GetIdentityKey_NullUri_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => Policy(s_insensitive).GetIdentityKey(null!));

	private static DocumentUri Doc(params string[] segments) => DocumentUri.FromLocalPath(Path.Combine(s_root, Path.Combine(segments)));

	private static DocumentUri Parse(string text)
	{
		Assert.IsTrue(DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? uri));
		return uri;
	}

	private static DocumentIdentityPolicy Policy(
		LocalPathComparisonPolicy defaultPathComparison,
		params (string Root, LocalPathComparisonPolicy Rule)[] volumes
	)
	{
		return new() { DefaultPathComparison = defaultPathComparison, VolumePathComparisons = volumes.ToDictionary(volume => volume.Root, volume => volume.Rule) };
	}

	private static DocumentUriComparer Comparer(LocalPathComparisonPolicy defaultPathComparison, params (string Root, LocalPathComparisonPolicy Rule)[] volumes)
	{
		return Policy(defaultPathComparison, volumes).Comparer;
	}
}

namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the walk that resolves a path on Linux and macOS, segment by segment, over a table of links that stands in for
/// the file system, so every rule of the walk runs on every platform and with no privilege to create a link.
/// </summary>
[TestClass]
public sealed class FinalPathResolverWalkTests
{
	private static readonly string s_root = Path.GetPathRoot(Path.GetTempPath())!;

	private readonly Dictionary<string, string> _links = new(StringComparer.Ordinal);
	private readonly HashSet<string> _entries = new(StringComparer.Ordinal) { s_root };
	private readonly HashSet<string> _unsearchable = new(StringComparer.Ordinal);

	private static string P(params string[] segments) => Path.Combine([s_root, .. segments]);

	// An entry that exists, which gives every folder above it the same.
	private string Entry(params string[] segments) => AddEntry(P(segments));

	private string AddEntry(string path)
	{
		for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
			_entries.Add(current);

		return path;
	}

	// A link at a path, which is no entry of its own, to a target spelled as the link spells it.
	private string Link(string path, string target)
	{
		AddEntry(Path.GetDirectoryName(path)!);
		_links[path] = target;

		return path;
	}

	private bool TryResolve(string path, out string finalPath) =>
		FinalPathResolver.TryResolveByLinks(
			path,
			link => _links.TryGetValue(link, out string? target) ? target : null,
			_entries.Contains,
			path => !_entries.Contains(path) && !_unsearchable.Contains(Path.GetDirectoryName(path)!),
			out finalPath
		);

	[TestMethod]
	public void TryResolveByLinks_OfAnExistingFile_ReturnsItsOwnPath()
	{
		string file = Entry("a", "b.txt");

		Assert.IsTrue(TryResolve(file, out string finalPath));
		Assert.AreEqual(file, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfTheRoot_ReturnsTheRoot()
	{
		Assert.IsTrue(TryResolve(s_root, out string finalPath));
		Assert.AreEqual(s_root, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAPathWhoseTailDoesNotExist_AppendsTheTail()
	{
		Entry("a");

		Assert.IsTrue(TryResolve(P("a", "new", "deeper.txt"), out string finalPath));
		Assert.AreEqual(P("a", "new", "deeper.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkWithAnAbsoluteTarget_ReturnsTheTarget()
	{
		string target = Entry("target.txt");
		string link = Link(P("link.txt"), target);

		Assert.IsTrue(TryResolve(link, out string finalPath));
		Assert.AreEqual(target, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkWhoseTargetIsRelative_ReadsItFromTheFolderOfTheLink()
	{
		string real = Entry("a", "real.txt");
		string link = Link(P("b", "link.txt"), Path.Combine("..", "a", "real.txt"));

		Assert.IsTrue(TryResolve(link, out string finalPath));
		Assert.AreEqual(real, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkWhoseTargetNamesAnEntryNextToIt_ReturnsThatEntry()
	{
		string real = Entry("a", "real.txt");
		string link = Link(P("a", "link.txt"), "real.txt");

		Assert.IsTrue(TryResolve(link, out string finalPath));
		Assert.AreEqual(real, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAFileBelowALinkToAFolderInTheMiddleOfThePath_FollowsThatLink()
	{
		string real = Entry("target", "sub", "real.txt");
		string link = Link(P("link"), P("target"));

		Assert.IsTrue(TryResolve(Path.Combine(link, "sub", "real.txt"), out string finalPath));
		Assert.AreEqual(real, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfATargetThatItselfPassesThroughALink_FollowsBothLinks()
	{
		string real = Entry("real", "a.txt");
		string folderLink = Link(P("folder-link"), P("real"));
		string fileLink = Link(P("file-link.txt"), Path.Combine(folderLink, "a.txt"));

		Assert.IsTrue(TryResolve(fileLink, out string finalPath));
		Assert.AreEqual(real, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAParentSegmentAfterALink_GoesUpFromThePlaceTheLinkLeadsTo()
	{
		// The segment ".." comes after a link to a deeper folder, so it leaves that folder and not the folder that holds the link.
		Entry("real", "deep");
		string real = Entry("real", "a.txt");
		string folderLink = Link(P("link"), P("real", "deep"));
		string fileLink = Link(P("file-link.txt"), Path.Combine(folderLink, "..", "a.txt"));

		Assert.IsTrue(TryResolve(fileLink, out string finalPath));
		Assert.AreEqual(real, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkToTheRoot_ReturnsTheRootAndWhatIsBelowIt()
	{
		string real = Entry("a", "b.txt");
		string link = Link(P("to-root"), s_root);

		Assert.IsTrue(TryResolve(link, out string finalPath));
		Assert.AreEqual(s_root, finalPath);

		Assert.IsTrue(TryResolve(Path.Combine(link, "a", "b.txt"), out string below));
		Assert.AreEqual(real, below);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAChainOfLinks_ReturnsTheFinalTarget()
	{
		string target = Entry("real.txt");
		string second = Link(P("second.txt"), target);
		string first = Link(P("first.txt"), second);

		Assert.IsTrue(TryResolve(first, out string finalPath));
		Assert.AreEqual(target, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAMissingFileBelowALinkToAFolder_AppendsItToTheTarget()
	{
		Entry("target");
		string link = Link(P("link"), P("target"));

		Assert.IsTrue(TryResolve(Path.Combine(link, "sub", "later.txt"), out string finalPath));
		Assert.AreEqual(P("target", "sub", "later.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkWhoseTargetDoesNotExist_ReturnsFalse()
	{
		string link = Link(P("dangling.txt"), P("missing.txt"));

		Assert.IsFalse(TryResolve(link, out string finalPath));
		Assert.AreEqual(string.Empty, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkWhoseTargetHasAMissingFolderOnTheWay_ReturnsFalse()
	{
		string link = Link(P("dangling.txt"), P("missing", "deeper", "file.txt"));

		Assert.IsFalse(TryResolve(link, out _));
	}

	[TestMethod]
	public void TryResolveByLinks_OfAPathBelowADanglingFolderLink_ReturnsFalse()
	{
		string link = Link(P("dangling"), P("missing"));

		Assert.IsFalse(TryResolve(Path.Combine(link, "file.txt"), out _));
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkThatEndsInADanglingLink_ReturnsFalse()
	{
		Link(P("dangling.txt"), P("missing.txt"));
		string link = Link(P("first.txt"), P("dangling.txt"));

		Assert.IsFalse(TryResolve(link, out _));
	}

	[TestMethod]
	public void TryResolveByLinks_OfALoopOfLinks_ReturnsFalse()
	{
		string first = P("first.txt");
		string second = P("second.txt");

		Link(first, second);
		Link(second, first);

		Assert.IsFalse(TryResolve(first, out _));
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkToItself_ReturnsFalse()
	{
		string link = P("self.txt");

		Link(link, link);

		Assert.IsFalse(TryResolve(link, out _));
	}

	[TestMethod]
	public void TryResolveByLinks_OfAChainThatTheWalkFollowsToItsLimit_ReturnsTheTarget()
	{
		string previous = Entry("real.txt");

		for (int i = 0; i < 40; i++)
			previous = Link(P($"link{i}.txt"), previous);

		Assert.IsTrue(TryResolve(previous, out string finalPath));
		Assert.AreEqual(P("real.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAChainLongerThanTheWalkFollows_ReturnsFalse()
	{
		string previous = Entry("real.txt");

		for (int i = 0; i < 41; i++)
			previous = Link(P($"link{i}.txt"), previous);

		Assert.IsFalse(TryResolve(previous, out _));
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkWhoseTargetCannotBeRead_ReturnsFalse()
	{
		Entry("a");

		Assert.IsFalse(
			FinalPathResolver.TryResolveByLinks(
				P("a", "b"),
				_ => throw new IOException("The reparse data is unreadable."),
				_ => true,
				_ => true,
				out string ioPath
			)
		);
		Assert.AreEqual(string.Empty, ioPath);

		Assert.IsFalse(FinalPathResolver.TryResolveByLinks(P("a", "b"), _ => throw new UnauthorizedAccessException(), _ => true, _ => true, out _));
	}

	[TestMethod]
	public void TryResolveByLinks_OfARawParentSegmentAfterALink_LeavesThePlaceTheLinkLeadsTo()
	{
		// The text /work/link/../secret names /work/secret, and the system reads it as the parent of the link target, which is /etc/secret.
		string linked = Entry("etc", "x");
		string secret = Entry("etc", "secret");
		Entry("work", "secret");
		string link = Link(P("work", "link"), linked);

		Assert.IsTrue(TryResolve(Path.Combine(link, "..", "secret"), out string finalPath));
		Assert.AreEqual(secret, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfARawParentSegmentAfterALinkAndAMissingTail_AppendsTheTailToTheParentOfTheTarget()
	{
		string linked = Entry("etc", "x");
		string link = Link(P("work", "link"), linked);

		Assert.IsTrue(TryResolve(Path.Combine(link, "..", "new", "file.txt"), out string finalPath));
		Assert.AreEqual(P("etc", "new", "file.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfARawParentSegmentThatLeavesAMissingName_ReadsTheLinksAfterItAgain()
	{
		string real = Entry("real", "a.txt");
		Link(P("work", "link"), P("real"));

		// "work/new" is not there, so the walk is in a missing tail when it reads "..", and it must read the link that follows.
		Assert.IsTrue(TryResolve(Path.Combine(P("work"), "new", "..", "link", "a.txt"), out string finalPath));
		Assert.AreEqual(real, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfDotSegmentsAndRepeatedSeparators_ReadsThemAsTheSystemDoes()
	{
		string real = Entry("a", "b.txt");

		Assert.IsTrue(
			TryResolve(
				P("a") + Path.DirectorySeparatorChar + Path.DirectorySeparatorChar + "." + Path.DirectorySeparatorChar + "b.txt",
				out string finalPath
			)
		);
		Assert.AreEqual(real, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAPartInAFolderThatCannotBeSearched_ReturnsFalse()
	{
		string locked = Entry("locked");

		_unsearchable.Add(locked);

		Assert.IsFalse(TryResolve(Path.Combine(locked, "link-or-file.txt"), out string finalPath));
		Assert.AreEqual(string.Empty, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAPartThatIsShownToBeAbsent_AppendsIt()
	{
		string folder = Entry("open");

		Assert.IsTrue(TryResolve(Path.Combine(folder, "later.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder, "later.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkThatCannotBeExaminedBecauseItsFolderIsLocked_ReturnsFalseAndNeverAppendsTheTail()
	{
		string locked = Entry("locked");

		_unsearchable.Add(locked);

		// The framework of a Unix-like system answers "no link" for a name in such a folder, and the walk must not read that as a part to be created.
		Assert.IsFalse(TryResolve(Path.Combine(locked, "inside", "deeper", "file.txt"), out _));
	}
}

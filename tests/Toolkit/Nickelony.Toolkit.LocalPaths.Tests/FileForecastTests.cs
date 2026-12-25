namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>Covers what a forecast tells of files and folders while none of the changes ran.</summary>
[TestClass]
public sealed class FileForecastTests
{
	private static readonly string s_root = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "forecast"));

	private static readonly string s_folder = Path.Combine(s_root, "folder");
	private static readonly string s_other = Path.Combine(s_root, "other");
	private static readonly string s_file = Path.Combine(s_folder, "a.txt");
	private static readonly string s_free = Path.Combine(s_folder, "b.txt");

	private FileForecast _files = new(LocalPathComparisonPolicy.CaseSensitive);

	[TestMethod]
	public void Find_OfAFileThatNoChangeTouches_TellsThatItIsWhereItIsNow()
	{
		_files = _files.AfterCreate(s_free, "text");

		ForeseenItem? item = _files.Find(s_file);

		Assert.IsNotNull(item);
		Assert.AreEqual(s_file, item.Path);
		Assert.AreEqual(s_file, item.DiskPath);
		Assert.IsFalse(item.IsUnknown);
		Assert.IsNull(item.Text);
		Assert.IsNull(item.SavedText);
	}

	[TestMethod]
	public void Find_AfterAMoveOfTheFolderAndOneOfTheFile_TellsWhereTheFileIsNow()
	{
		string movedFile = Path.Combine(s_other, "c.txt");

		_files = _files.AfterMove(s_folder, s_other);
		_files = _files.AfterMove(Path.Combine(s_other, "a.txt"), movedFile);

		Assert.AreEqual(s_file, _files.Find(movedFile)?.DiskPath);
		Assert.AreEqual(s_free, _files.Find(Path.Combine(s_other, "b.txt"))?.DiskPath);
		Assert.IsNull(_files.Find(Path.Combine(s_other, "a.txt")));
		Assert.IsNull(_files.Find(s_file));
		Assert.IsNull(_files.Find(s_folder));
	}

	[TestMethod]
	public void Find_AfterAWrite_TellsTheTextAndWhetherItIsSaved()
	{
		_files = _files.AfterWrite(s_file, "saved", isSaved: true);
		_files = _files.AfterWrite(s_file, "typed", isSaved: false);
		_files = _files.AfterMove(s_file, s_free);

		Assert.AreEqual("typed", _files.Find(s_free)?.Text);
		Assert.AreEqual("saved", _files.Find(s_free)?.SavedText);
		Assert.AreEqual(s_file, _files.Find(s_free)?.DiskPath);
	}

	[TestMethod]
	public void Find_BelowAFolderThatAChangeBrings_KnowsNoContent()
	{
		_files = _files.AfterDelete(s_folder);
		_files = _files.AfterReturn(s_folder);

		Assert.IsTrue(_files.Find(s_folder)?.IsUnknown);
		Assert.IsTrue(_files.Find(s_file)?.IsUnknown);
		Assert.IsNull(_files.Find(s_file)?.DiskPath);
		Assert.IsTrue(_files.WillExist(s_folder, _ => false));
		Assert.IsNull(_files.WillExist(s_file, _ => true));

		_files = _files.AfterCreate(s_folder, text: null);

		Assert.IsNull(_files.Find(s_file), "A new folder is empty.");
	}

	[TestMethod]
	public void Move_ThatChangesOnlyTheCase_KeepsTheFileOnACaseInsensitiveVolume()
	{
		FileForecast files = new(LocalPathComparisonPolicy.CaseInsensitive);
		string upper = Path.Combine(s_folder, "A.TXT");

		files = files.AfterMove(s_file, upper);

		Assert.AreEqual(s_file, files.Find(s_file)?.DiskPath);
		Assert.AreEqual(upper, files.Follow(s_file)?.Path);
	}

	[TestMethod]
	public void Follow_OfAFileWhosePlaceAnotherOneTakes_FindsTheFileAndNotTheOther()
	{
		_files = _files.AfterMove(s_file, s_other);
		_files = _files.AfterMove(s_free, s_file);

		Assert.AreEqual(s_other, _files.Follow(s_file)?.Path);
		Assert.AreEqual(s_file, _files.Follow(s_free)?.Path);

		_files = _files.AfterDelete(s_other);

		Assert.IsNull(_files.Follow(s_file));
	}

	[TestMethod]
	public void Follow_OfAFileThatAChangeBringsBack_FindsWhereItGoesThen()
	{
		string moved = Path.Combine(s_other, "a.txt");
		string movedAgain = Path.Combine(s_other, "b.txt");

		_files = _files.AfterMove(s_folder, s_other);
		_files = _files.AfterReturn(moved);
		_files = _files.AfterMove(moved, movedAgain);

		Assert.AreEqual(movedAgain, _files.Follow(s_file)?.Path, "The place of a file that is gone goes with its folder.");

		_files = _files.AfterDelete(movedAgain);
		Assert.IsNull(_files.Follow(s_file));

		_files = _files.AfterCreate(movedAgain, "text");
		Assert.AreEqual("text", _files.Follow(s_file)?.Text);
	}

	[TestMethod]
	public void Follow_OfAStoredFile_FindsWhereAChangeBringsIt()
	{
		string stored = Path.Combine(s_other, "stored", "a.txt");

		_files = _files.AfterReturn(s_file, stored);
		_files = _files.AfterMove(s_folder, Path.Combine(s_root, "moved"));

		Assert.AreEqual(Path.Combine(s_root, "moved", "a.txt"), _files.Follow(stored)?.Path);
		Assert.AreEqual(Path.Combine(s_root, "moved", "a.txt"), _files.Follow(s_file)?.Path);
	}

	[TestMethod]
	public void AStoredFolderThatAChangeBringsBack_HoldsWhatTheStoreHas()
	{
		string stored = Path.Combine(s_other, "stored", "folder");

		_files = _files.AfterDelete(s_folder);
		_files = _files.AfterReturn(s_folder, stored);

		Assert.AreEqual(Path.Combine(stored, "a.txt"), _files.Find(s_file)?.DiskPath);
		Assert.AreEqual(s_file, _files.Follow(s_file)?.Path);

		_files = _files.AfterMove(s_file, Path.Combine(s_other, "a.txt"));
		Assert.IsEmpty(_files.ListEntries(s_folder, now => now == stored ? [Path.Combine(stored, "a.txt")] : []));
	}

	[TestMethod]
	public void Follow_OfALostFile_IgnoresTheOneThatHasItsPlace()
	{
		Assert.IsNull(_files.Follow(s_file, isLost: true));

		_files = _files.AfterDelete(s_file);
		_files = _files.AfterReturn(s_file);
		Assert.IsNull(_files.Follow(s_file, isLost: true), "The change brings the other one back.");
		Assert.AreEqual(s_file, _files.Follow(s_file)?.Path);

		_files = _files.AfterMove(s_file, s_free);
		Assert.IsNull(_files.Follow(s_file, isLost: true));

		_files = _files.AfterReturn(s_file);
		Assert.AreEqual(s_file, _files.Follow(s_file, isLost: true)?.Path);
		Assert.AreEqual(s_free, _files.Follow(s_file)?.Path);
	}

	[TestMethod]
	public void Follow_OfANameThatIsNoPath_CountsItAsAnItemOfItsOwn()
	{
		_files = _files.AfterWrite("untitled:Untitled-1", "text", isSaved: false);

		Assert.AreEqual("text", _files.Follow("untitled:Untitled-1")?.Text);
		Assert.IsNull(_files.Follow("untitled:Untitled-2")?.Text);
	}

	[TestMethod]
	public void ListEntries_OfAMovedFolder_ListsWhatItWillHold()
	{
		string added = Path.Combine(s_other, "new.txt");
		string deeper = Path.Combine(s_other, "sub", "deep.txt");

		_files = _files.AfterMove(s_folder, s_other);
		_files = _files.AfterDelete(Path.Combine(s_other, "b.txt"));
		_files = _files.AfterCreate(added, "text");
		_files = _files.AfterWrite(deeper, "text", isSaved: true);

		IReadOnlyList<string> entries = _files.ListEntries(
			s_other,
			now => now == s_folder ? [s_file, s_free, Path.Combine(s_folder, "sub"), Path.Combine(s_folder, "rest.txt")] : []
		);

		string[] expected = [Path.Combine(s_other, "a.txt"), Path.Combine(s_other, "sub"), Path.Combine(s_other, "rest.txt"), added];

		CollectionAssert.AreEquivalent(expected, entries.ToArray());
		Assert.IsEmpty(_files.ListEntries(s_folder, _ => [s_file]));
	}

	[TestMethod]
	public void Of_ForeseesTheChangesInTheirOrderAndPassesOverOthers()
	{
		object[] changes = [new ScriptedChange(files => files.AfterMove(s_file, s_free)), new(), new ScriptedChange(files => files.AfterMove(s_free, s_other))];

		Assert.AreEqual(s_other, FileForecast.Of(changes, isRedo: false, LocalPathComparisonPolicy.CaseSensitive).Follow(s_file)?.Path);
	}

	// Every order of a few changes is made in a forecast and in a tree, which then have to tell the same.
	[TestMethod]
	public void EachOrderOfAFewChanges_LeavesWhatTheForecastTells()
	{
		string[] paths = [Path.Combine(s_root, "d"), Path.Combine(s_root, "d", "a"), Path.Combine(s_root, "e"), Path.Combine(s_root, "e", "a")];

		IReadOnlyList<Step> steps =
		[
			.. from path in paths from kind in new[] { StepKind.Create, StepKind.Bring, StepKind.Delete } select new Step(kind, path, path),
			.. from source in paths from target in paths where source != target select new Step(StepKind.Move, source, target),
			new Step(StepKind.Restore, paths[0], paths[0]),
			new Step(StepKind.Restore, paths[2], paths[2]),
		];

		List<Step> order = [];
		int compared = 0;

		Compare(depth: 0);
		Assert.IsGreaterThan(1000, compared);

		void Compare(int depth)
		{
			TestTree tree = new(paths[0], paths[1], paths[2]);
			IReadOnlySet<string> before = tree.Paths.Concat(TestTree.Stored).ToHashSet();
			FileForecast files = new(LocalPathComparisonPolicy.CaseSensitive);

			// A change that cannot run is none of a step.
			foreach (Step step in order)
			{
				if (!tree.TryRun(step, ref files))
					return;
			}

			string label = string.Join(", ", order);
			compared++;

			foreach (string path in paths)
			{
				bool exists = tree.Paths.Contains(path);

				Assert.AreEqual(exists, files.WillExist(path, before.Contains) ?? exists, $"{label}: {path}");
				Assert.AreEqual(tree.FindOrigin(path), exists ? files.Find(path)?.DiskPath : null, $"{label}: the origin of {path}");

				if (before.Contains(path) && tree.Follow(path) is { } moved)
					Assert.AreEqual(moved, files.Follow(path)?.Path, $"{label}: the new place of {path}");
			}

			foreach (string stored in TestTree.Stored)
			{
				if (tree.Follow(stored) is { } restored)
					Assert.AreEqual(restored, files.Follow(stored)?.Path, $"{label}: the new place of {stored}");
			}

			if (depth == 4)
				return;

			foreach (Step step in steps)
			{
				order.Add(step);
				Compare(depth + 1);
				order.RemoveAt(order.Count - 1);
			}
		}
	}

	private enum StepKind
	{
		Create,
		Bring,
		Delete,
		Move,
		Restore,
	}

	private sealed record Step(StepKind Kind, string Path, string NewPath);

	private sealed class ScriptedChange(Func<FileForecast, FileForecast> foresee) : IForeseeableFileChange
	{
		public FileForecast Foresee(FileForecast files, bool isRedo) => foresee(files);
	}

	/// <summary>A tree of files in memory that knows where each item was at first, beside a store that holds one folder.</summary>
	private sealed class TestTree
	{
		private static readonly string s_store = Path.Combine(s_root, "store", "folder");

		private Dictionary<string, string?> _origins;
		private bool _isStoreEmpty;

		internal TestTree(params string[] paths) => _origins = paths.ToDictionary(path => path, path => (string?)path);

		internal static IReadOnlyList<string> Stored { get; } = [s_store, Path.Combine(s_store, "a")];

		internal IReadOnlySet<string> Paths => _origins.Keys.ToHashSet();

		internal string? FindOrigin(string path) => _origins.GetValueOrDefault(path);

		internal string? Follow(string origin) => _origins.FirstOrDefault(item => item.Value == origin).Key;

		internal bool TryRun(Step step, ref FileForecast files)
		{
			(StepKind kind, string path, string newPath) = step;
			bool isPlace = !_origins.ContainsKey(newPath) && (Path.GetDirectoryName(newPath) == s_root || _origins.ContainsKey(Path.GetDirectoryName(newPath)!));

			switch (kind)
			{
				case StepKind.Create or StepKind.Bring when isPlace:
					_origins[path] = null;

					if (kind == StepKind.Create)
						files = files.AfterCreate(path, text: null);
					else
						files = files.AfterReturn(path);

					return true;

				case StepKind.Restore when isPlace && !_isStoreEmpty:
					foreach (string stored in Stored)
						_origins[path + stored[s_store.Length..]] = stored;

					_isStoreEmpty = true;
					files = files.AfterReturn(path, s_store);
					return true;

				case StepKind.Delete when _origins.ContainsKey(path):
					_origins = _origins.Where(item => !IsSelfOrBelow(item.Key, path)).ToDictionary();
					files = files.AfterDelete(path);
					return true;

				case StepKind.Move when isPlace && _origins.ContainsKey(path) && !IsSelfOrBelow(newPath, path):
					_origins = _origins.ToDictionary(item => IsSelfOrBelow(item.Key, path) ? newPath + item.Key[path.Length..] : item.Key, item => item.Value);
					files = files.AfterMove(path, newPath);
					return true;

				default:
					return false;
			}
		}

		private static bool IsSelfOrBelow(string path, string folder) =>
			LocalPath.IsFolderOrDescendant(path, folder, LocalPathComparisonPolicy.CaseSensitive);
	}
}

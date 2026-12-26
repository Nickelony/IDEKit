using System.Globalization;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Turns a request to create, rename, move, copy or delete into the plan of the steps that do it, reading the disk
/// and changing nothing.
/// </summary>
/// <remarks>
/// <para>
/// A name typed for a creation follows the syntax of code editors:
/// <list type="bullet">
/// <item><description>Both slashes separate segments on every system.</description></item>
/// <item>
/// <description>
/// Every segment but the last is a folder that is reused when it exists and created when it does not.
/// </description>
/// </item>
/// <item><description>A trailing slash makes the last segment a folder too.</description></item>
/// <item>
/// <description>A leading slash, a segment of dots and a segment that exists as a file are refused.</description>
/// </item>
/// </list>
/// Nothing is trimmed silently.
/// </para>
/// <para>
/// A move, a copy and a delete act on the roots of the paths given: an item below another given item is carried
/// along with it. A folder is never moved or copied into itself, and a move into its own folder changes nothing.
/// </para>
/// <para>
/// With a <see cref="FileNestingPolicy"/>, the rename of a file also renames the files
/// that nest under it, so they keep their place. A nested file whose new name is taken or invalid keeps its name,
/// and the plan carries a warning that says so.
/// </para>
/// </remarks>
public sealed class FileOperationPlanner
{
	private readonly IFileTreeFileSystem _fileSystem;
	private readonly FileNestingPolicy? _nesting;
	private readonly FileOperationMessages _messages;

	/// <summary>Creates a planner.</summary>
	/// <param name="fileSystem">The file system the plans are made against.</param>
	/// <param name="namePolicy">
	/// The naming rules, or <see langword="null"/> for the rules of the current platform.
	/// </param>
	/// <param name="nesting">
	/// The rules whose nested files follow the rename of their parent, or <see langword="null"/> for a rename
	/// of one item.
	/// </param>
	/// <param name="messages">
	/// The texts of the issues and the labels of the plans, or <see langword="null"/> for
	/// <see cref="FileOperationMessages.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="fileSystem"/> is <see langword="null"/>.</exception>
	public FileOperationPlanner(
		IFileTreeFileSystem fileSystem,
		FileNamePolicy? namePolicy = null,
		FileNestingPolicy? nesting = null,
		FileOperationMessages? messages = null
	)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);

		_fileSystem = fileSystem;
		NamePolicy = namePolicy ?? FileNamePolicy.ForCurrentPlatform;
		_nesting = nesting;
		_messages = messages ?? FileOperationMessages.Default;
	}

	/// <summary>The naming rules of the planner.</summary>
	public FileNamePolicy NamePolicy { get; }

	/// <summary>The texts of the issues and the labels of the plans.</summary>
	public FileOperationMessages Messages => _messages;

	/// <summary>
	/// Creates a planner over the same file system that remembers each folder it lists for a short time.
	/// </summary>
	/// <param name="lifetime">How long a listing stays valid.</param>
	/// <param name="timeProvider">The clock of the lifetime, or <see langword="null"/> for the system clock.</param>
	/// <returns>
	/// A planner for the name check of an edit box, which runs on every key. Its plans can be as stale as the lifetime,
	/// so an operation is planned by the planner of the service.
	/// </returns>
	public FileOperationPlanner WithListingCache(TimeSpan lifetime, TimeProvider? timeProvider = null) =>
		new(new ListingCacheFileSystem(_fileSystem, lifetime, timeProvider ?? TimeProvider.System), NamePolicy, _nesting, _messages);

	/// <summary>Plans the creation of a file or a folder, and of the folders above it that do not exist.</summary>
	/// <param name="parentFolderPath">The folder that receives the new item.</param>
	/// <param name="rawInput">What the user typed, such as <c>a/b/c.txt</c>.</param>
	/// <param name="isFolder">Whether the last segment is a folder even without a trailing slash.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="parentFolderPath"/> or <paramref name="rawInput"/> is <see langword="null"/>.
	/// </exception>
	public FileOperationPlan PlanCreate(string parentFolderPath, string rawInput, bool isFolder)
	{
		ArgumentNullException.ThrowIfNull(parentFolderPath);
		ArgumentNullException.ThrowIfNull(rawInput);

		string text = rawInput.Replace('\\', '/');

		if (text.StartsWith('/'))
			return Refuse(_messages.CreateLabel, _messages.LeadingSlash);

		string[] segments = text.Split('/', StringSplitOptions.RemoveEmptyEntries);

		if (segments.Length == 0)
			return Refuse(_messages.CreateLabel, _messages.NameRequired);

		FileOperationIssue? warning = null;

		foreach (string segment in segments)
		{
			FileOperationIssue? issue = segment is "." or ".."
				? new FileOperationIssue(FileOperationSeverity.Error, FileOperationMessages.Format(_messages.InvalidNameFormat, segment))
				: NamePolicy.Validate(segment, _messages);

			if (issue is { Severity: FileOperationSeverity.Error })
				return Refuse(_messages.CreateLabel, issue.Message);

			warning ??= issue;
		}

		bool lastIsFolder = isFolder || text.EndsWith('/');
		List<FileOperationStep> steps = [];
		string current = parentFolderPath;

		for (int index = 0; index < segments.Length; index++)
		{
			string segment = segments[index];
			bool isLast = index == segments.Length - 1;
			FileTreeEntry? existing = FindEntry(current, segment);

			if (existing is { } entry)
			{
				if (isLast)
					return Refuse(_messages.CreateLabel, FileOperationMessages.Format(_messages.AlreadyExistsInFolderFormat, segment));

				if (!entry.IsDirectory)
					return Refuse(_messages.CreateLabel, FileOperationMessages.Format(_messages.FileCannotHoldFormat, segment, segments[index + 1]));

				current = entry.FilePath;
				continue;
			}

			current = Combine(current, segment);
			steps.Add(new FileOperationStep(!isLast || lastIsFolder ? FileOperationStepKind.CreateFolder : FileOperationStepKind.CreateFile, current));
		}

		return new FileOperationPlan(LabelItem(steps, _messages), steps)
		{
			Issue = warning,
			CreatedPaths = [current],
		};
	}

	/// <summary>Plans the rename of a file or a folder within its folder.</summary>
	/// <param name="path">The item.</param>
	/// <param name="newName">The new name: one segment, because a slash would move the item.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="path"/> or <paramref name="newName"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A rename that only changes the case on a case-insensitive file system goes through a temporary name.
	/// A file that the nesting policy of the planner puts under the item takes the new name that its rule gives,
	/// after the item, so an undo puts them all back.
	/// </remarks>
	public FileOperationPlan PlanRename(string path, string newName)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(newName);

		string name = Path.GetFileName(path);
		string? parent = Path.GetDirectoryName(path);

		if (parent is null)
			return Refuse(_messages.RenameLabel, _messages.RootCannotBeRenamed);

		if (newName.Contains('/', StringComparison.Ordinal) || newName.Contains('\\', StringComparison.Ordinal))
			return Refuse(_messages.RenameLabel, _messages.SlashInRename);

		FileOperationIssue? issue = NamePolicy.Validate(newName, _messages);

		if (issue is { Severity: FileOperationSeverity.Error })
			return Refuse(_messages.RenameLabel, issue.Message);

		if (string.Equals(name, newName, StringComparison.Ordinal))
			return new FileOperationPlan(FileOperationMessages.Format(_messages.RenameItemLabelFormat, name), []) { Issue = issue };

		string destination = Combine(parent, newName);
		FileTreeEntry? sibling = FindEntry(parent, newName);

		if (sibling is { } other && !NamePolicy.PathComparison.Comparer.Equals(Path.GetFullPath(other.FilePath), Path.GetFullPath(path)))
			return Refuse(_messages.RenameLabel, FileOperationMessages.Format(_messages.AlreadyExistsInFolderFormat, newName));

		List<FileOperationStep> steps = [];

		AddRename(steps, folder: parent, path, destination, viaTemporaryName: sibling is not null);

		FileOperationIssue? nestedIssue = AddFollowingRenames(steps, folder: parent, name, newName);

		return new FileOperationPlan(FileOperationMessages.Format(_messages.RenameToLabelFormat, name, newName), steps)
		{
			Issue = issue ?? nestedIssue,
			CreatedPaths = [destination],
		};
	}

	/// <summary>Finds the items that a move or a copy would put where another item is.</summary>
	/// <param name="sourcePaths">The items to move or copy.</param>
	/// <param name="destinationFolderPath">The path of the folder that receives them.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="sourcePaths"/> or <paramref name="destinationFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// An item that is already in the destination folder conflicts with nothing, for a move and for a copy alike, because a
	/// move leaves it where it is and <see cref="PlanTransfer"/> gives the copy of it a new name. A folder conflicts with
	/// nothing inside itself, because <see cref="PlanTransfer"/> refuses it. Both hold as well when a link leads there.
	/// </remarks>
	public IReadOnlyList<FileConflict> FindTransferConflicts(IReadOnlyList<string> sourcePaths, string destinationFolderPath)
	{
		ArgumentNullException.ThrowIfNull(sourcePaths);
		ArgumentNullException.ThrowIfNull(destinationFolderPath);

		List<FileConflict> conflicts = [];

		foreach (string source in GetRoots(sourcePaths))
		{
			FileTreeEntry? found = FindEntry(destinationFolderPath, Path.GetFileName(source));

			if (found is { } existing && !IsAlreadyThere(source, destinationFolderPath, found) && !IsInside(destinationFolderPath, source))
				conflicts.Add(new FileConflict(source, existing.FilePath, existing.IsDirectory));
		}

		return conflicts;
	}

	/// <summary>Plans the move or the copy of items into a folder.</summary>
	/// <param name="sourcePaths">The items.</param>
	/// <param name="destinationFolderPath">The path of the folder that receives them.</param>
	/// <param name="mode">Whether the items move or are copied.</param>
	/// <param name="resolutions">
	/// What happens to each item that lands on an existing one, by the path of the item that moves or copies;
	/// an item with no entry keeps both.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="sourcePaths"/> or <paramref name="destinationFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// An item keeps both, whatever its resolution says, when overwriting would destroy another item of the same call: one
	/// that takes the name already, or one that is the existing item or lies inside it.
	/// </remarks>
	public FileOperationPlan PlanTransfer(
		IReadOnlyList<string> sourcePaths,
		string destinationFolderPath,
		FileTransferMode mode,
		IReadOnlyDictionary<string, FileConflictPolicy>? resolutions = null
	)
	{
		ArgumentNullException.ThrowIfNull(sourcePaths);
		ArgumentNullException.ThrowIfNull(destinationFolderPath);

		bool copy = mode == FileTransferMode.Copy;
		string verb = copy ? _messages.CopyLabel : _messages.MoveLabel;

		if (!_fileSystem.DirectoryExists(destinationFolderPath))
			return Refuse(verb, FileOperationMessages.Format(_messages.FolderMissingFormat, Path.GetFileName(destinationFolderPath)));

		List<FileOperationStep> steps = [];
		List<string> results = [];
		HashSet<string> planned = new(NamePolicy.PathComparison.Comparer);
		HashSet<string>? itemPlaces = null;
		List<string> sources = GetRoots(sourcePaths);
		bool reversible = true;

		foreach (string source in sources)
		{
			string name = Path.GetFileName(source);
			bool isFolder = _fileSystem.DirectoryExists(source);

			if (isFolder && IsInside(destinationFolderPath, source))
				return Refuse(verb, FileOperationMessages.Format(copy ? _messages.CopyIntoItselfFormat : _messages.MoveIntoItselfFormat, name));

			FileTreeEntry? existing = FindEntry(destinationFolderPath, name);
			bool alreadyThere = IsAlreadyThere(source, destinationFolderPath, existing);

			if (alreadyThere && !copy)
				continue;

			string destinationName = name;
			bool overwrite = false;

			if (existing is not null || alreadyThere)
			{
				FileConflictPolicy policy = FileConflictPolicy.KeepBoth;

				if (!alreadyThere && resolutions is not null && resolutions.TryGetValue(source, out FileConflictPolicy resolved))
					policy = resolved;

				if (policy == FileConflictPolicy.Overwrite)
				{
					string replaced = Combine(destinationFolderPath, name);
					itemPlaces ??= GetPlacesWithItems(sources);

					// Another item of this call lands there already, or is there or below it, and overwriting would destroy it.
					if (planned.Contains(replaced) || itemPlaces.Contains(replaced) || itemPlaces.Contains(GetFinalPath(replaced)))
						policy = FileConflictPolicy.KeepBoth;
				}

				if (policy == FileConflictPolicy.Skip)
					continue;

				if (policy == FileConflictPolicy.Cancel)
					return Refuse(verb, _messages.OperationCanceled);

				if (policy == FileConflictPolicy.Overwrite && existing?.IsDirectory != isFolder)
					return Refuse(verb, FileOperationMessages.Format(_messages.CannotReplaceOtherKindFormat, name));

				if (policy == FileConflictPolicy.Overwrite)
				{
					overwrite = true;
					reversible = false;
				}
				else
				{
					destinationName = FileNamePolicy.GetUniqueName(
						name,

						candidate =>
							FindEntry(destinationFolderPath, candidate) is not null || planned.Contains(Combine(destinationFolderPath, candidate)),

						isFolder,
						_messages
					);
				}
			}
			else if (planned.Contains(Combine(destinationFolderPath, name)))
			{
				destinationName = FileNamePolicy.GetUniqueName(
					name,

					candidate =>
						FindEntry(destinationFolderPath, candidate) is not null || planned.Contains(Combine(destinationFolderPath, candidate)),

					isFolder,
					_messages
				);
			}

			string destination = Combine(destinationFolderPath, destinationName);

			_ = planned.Add(destination);
			results.Add(destination);

			steps.Add(
				new FileOperationStep(copy ? FileOperationStepKind.Copy : FileOperationStepKind.Move, destination)
				{
					SourcePath = source,
					Overwrite = overwrite,
				}
			);
		}

		string label =
			steps.Count == 1
				? LabelItem(steps, _messages)
				: (copy ? _messages.CopyItemsLabelFormat : _messages.MoveItemsLabelFormat).Format(steps.Count, CultureInfo.CurrentCulture);

		return new FileOperationPlan(label, steps) { CreatedPaths = results, IsReversible = reversible };
	}

	/// <summary>Plans the delete of items, for good or into the trash.</summary>
	/// <param name="paths">The items to delete.</param>
	/// <param name="toTrash">
	/// Whether the items move into a trash, which makes the plan reversible; a delete for good is not. Only a service
	/// that has a trash runs such a plan.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
	public FileOperationPlan PlanDelete(IReadOnlyList<string> paths, bool toTrash = false)
	{
		ArgumentNullException.ThrowIfNull(paths);

		FileOperationStep[] steps = [.. GetRoots(paths).Select(path => new FileOperationStep(FileOperationStepKind.Delete, path) { ToTrash = toTrash })];
		string label =
			steps.Length == 1
				? LabelItem(steps, _messages)
				: _messages.DeleteItemsLabelFormat.Format(steps.Length, CultureInfo.CurrentCulture);

		return new FileOperationPlan(label, steps) { IsReversible = toTrash };
	}

	/// <summary>Builds the plan that reverts steps that ran.</summary>
	/// <param name="label">The label of the operation that ran.</param>
	/// <param name="completedSteps">The steps that ran, in order.</param>
	/// <param name="messages">The texts that word the label of the inverse plan.</param>
	/// <returns>The inverse steps in reverse order, or <see langword="null"/> when a step cannot be reverted.</returns>
	internal static FileOperationPlan? CreateInverse(string label, IReadOnlyList<FileOperationStep> completedSteps, FileOperationMessages messages)
	{
		List<FileOperationStep> inverse = [];

		foreach (FileOperationStep step in completedSteps.Reverse())
		{
			switch (step.Kind)
			{
				case FileOperationStepKind.CreateFolder:
				case FileOperationStepKind.CreateFile:
					inverse.Add(new FileOperationStep(FileOperationStepKind.Delete, step.TargetPath) { OnlyIfEmpty = true });
					break;

				case FileOperationStepKind.Move when !step.Overwrite && step.SourcePath is not null:
					inverse.Add(new FileOperationStep(FileOperationStepKind.Move, step.SourcePath) { SourcePath = step.TargetPath });
					break;

				case FileOperationStepKind.Copy when !step.Overwrite:
					inverse.Add(new FileOperationStep(FileOperationStepKind.Delete, step.TargetPath) { Copied = step.Copied });
					break;

				case FileOperationStepKind.Delete when step.ToTrash && step.TrashToken is { } token:
					inverse.Add(new FileOperationStep(FileOperationStepKind.Restore, step.TargetPath) { TrashToken = token });
					break;

				default:
					return null;
			}
		}

		return new FileOperationPlan(FileOperationMessages.Format(messages.UndoLabelFormat, label), inverse);
	}

	/// <summary>Splits a plan into one for each item, so the undo of one item does without another that is gone.</summary>
	/// <param name="plan">The plan, whose steps ran.</param>
	/// <param name="messages">The texts that word the label of each item.</param>
	/// <returns>The plans in the order of their steps, or the plan itself when it changed one item.</returns>
	/// <remarks>
	/// Steps that build on each other belong to one item: the folders above a new file, and the two moves of a rename that only
	/// changes the case.
	/// </remarks>
	internal static IReadOnlyList<FileOperationPlan> SplitItems(FileOperationPlan plan, FileOperationMessages messages)
	{
		List<List<FileOperationStep>> items = [];

		foreach (FileOperationStep step in plan.Steps)
		{
			if (items.Count > 0 && items[^1][^1].TargetPath == (step.SourcePath ?? Path.GetDirectoryName(step.TargetPath)))
				items[^1].Add(step);
			else
				items.Add([step]);
		}

		return items.Count == 1 ? [plan] : [.. items.Select(steps => plan with { Label = LabelItem(steps, messages), Steps = steps })];
	}

	/// <summary>Finds the folder that a paste into an item targets.</summary>
	/// <param name="path">The item.</param>
	/// <returns>
	/// The item itself when it is a folder, otherwise the folder above it, or <see langword="null"/> when the path
	/// has no parent.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public string? GetFolderOf(string path)
	{
		ArgumentNullException.ThrowIfNull(path);
		return _fileSystem.DirectoryExists(path) ? path : Path.GetDirectoryName(path);
	}

	private static string LabelItem(IReadOnlyList<FileOperationStep> steps, FileOperationMessages messages)
	{
		string target = steps[^1].TargetPath;
		string source = steps[0].SourcePath ?? target;
		string name = Path.GetFileName(source);

		return steps[^1].Kind switch
		{
			FileOperationStepKind.Copy => FileOperationMessages.Format(messages.CopyItemLabelFormat, name),
			FileOperationStepKind.Delete => FileOperationMessages.Format(messages.DeleteItemLabelFormat, name),

			FileOperationStepKind.Move when Path.GetDirectoryName(source) == Path.GetDirectoryName(target) =>
				FileOperationMessages.Format(messages.RenameToLabelFormat, name, Path.GetFileName(target)),

			FileOperationStepKind.Move => FileOperationMessages.Format(messages.MoveItemLabelFormat, name),
			_ => FileOperationMessages.Format(messages.CreateItemLabelFormat, Path.GetFileName(target)),
		};
	}

	// A rename that only changes the case of a name on a case-insensitive file system leaves the name taken, so it goes through a temporary name.
	private static void AddRename(List<FileOperationStep> steps, string folder, string source, string destination, bool viaTemporaryName)
	{
		if (!viaTemporaryName)
		{
			steps.Add(new FileOperationStep(FileOperationStepKind.Move, destination) { SourcePath = source });
			return;
		}

		string temporary = Combine(folder, $".{Guid.NewGuid():N}.rename");

		steps.Add(new FileOperationStep(FileOperationStepKind.Move, temporary) { SourcePath = source });
		steps.Add(new FileOperationStep(FileOperationStepKind.Move, destination) { SourcePath = temporary });
	}

	// Renames the files that nest under a renamed file, each by the name its rule gives. A file whose new name is invalid or taken by another item keeps
	// its name, and the first of them is the warning of the plan.
	private FileOperationIssue? AddFollowingRenames(List<FileOperationStep> steps, string folder, string name, string newName)
	{
		if (_nesting is null)
			return null;

		IReadOnlyList<FileTreeEntry> entries = ReadDirectoryOrEmpty(folder);
		string[] files = [.. entries.Where(entry => !entry.IsDirectory).Select(entry => entry.Name)];

		if (!files.Contains(name, NamePolicy.PathComparison.Comparer))
			return null;

		HashSet<string> taken = new(NamePolicy.PathComparison.Comparer) { newName };
		FileOperationIssue? warning = null;

		foreach ((string nestedName, string renamed) in _nesting.GetFollowingNames(files, name, newName))
		{
			bool isSameFile = NamePolicy.NamesAreEqual(nestedName, renamed);
			bool isTaken = taken.Contains(renamed) || (!isSameFile && entries.Any(entry => NamePolicy.NamesAreEqual(entry.Name, renamed)));

			FileOperationIssue? issue = NamePolicy.Validate(renamed, _messages);

			if (isTaken || issue is { Severity: FileOperationSeverity.Error })
			{
				warning ??= new FileOperationIssue(
					FileOperationSeverity.Warning,

					!isTaken && issue is { } invalid
						? FileOperationMessages.Format(_messages.KeepsNameInvalidFormat, nestedName, invalid.Message)
						: FileOperationMessages.Format(_messages.KeepsNameTakenFormat, nestedName, renamed)
				);

				continue;
			}

			_ = taken.Add(renamed);
			AddRename(steps, folder, source: Combine(folder, nestedName), destination: Combine(folder, renamed), viaTemporaryName: isSameFile);
		}

		return warning;
	}

	private IReadOnlyList<FileTreeEntry> ReadDirectoryOrEmpty(string folder)
	{
		try
		{
			return _fileSystem.ReadDirectory(folder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return [];
		}
	}

	private static FileOperationPlan Refuse(string label, string message) =>
		new(label, []) { Issue = new FileOperationIssue(FileOperationSeverity.Error, message) };

	private static string Combine(string folder, string name) => LocalPath.Normalize(Path.Combine(folder, name));

	private bool SamePath(string? left, string right) =>
		left is not null && NamePolicy.PathComparison.Comparer.Equals(LocalPath.Normalize(left), LocalPath.Normalize(right));

	// Whether a folder is another one or lies below it, by the text of the paths or by where the links on the way lead.
	private bool IsInside(string folder, string otherFolder)
	{
		return LocalPath.IsFolderOrDescendant(LocalPath.Normalize(folder), LocalPath.Normalize(otherFolder), NamePolicy.PathComparison)
			|| LocalPath.IsFolderOrDescendant(GetFinalPath(folder), GetFinalPath(otherFolder), NamePolicy.PathComparison);
	}

	// Whether the item of that name in a folder is the source itself, or what the source leads to as a link. Replacing it would lose the content.
	private bool IsAlreadyThere(string source, string folder, FileTreeEntry? existing)
	{
		if (SamePath(Path.GetDirectoryName(source), folder))
			return true;

		if (existing is null || Path.GetDirectoryName(source) is not { } sourceFolder)
			return false;

		string name = Path.GetFileName(source);
		string place = Path.Join(GetFinalPath(folder), name);
		StringComparer comparer = NamePolicy.PathComparison.Comparer;

		return comparer.Equals(place, Path.Join(GetFinalPath(sourceFolder), name)) || comparer.Equals(place, GetFinalPath(source));
	}

	// A path that the local disk does not know, such as one of a virtual file system, comes back as it is.
	private static string GetFinalPath(string path) => LocalPath.TryGetFinalPath(path, out string finalPath) ? finalPath : LocalPath.Normalize(path);

	private FileTreeEntry? FindEntry(string folder, string name)
	{
		// A listing grows with the folder, and only its own system compares names as the policy does. A planner that remembers listings has them.
		if (NamePolicy.Style == FileNamePolicy.ForCurrentPlatform.Style && _fileSystem is not ListingCacheFileSystem)
			return FindEntryOnDisk(folder, name);

		foreach (FileTreeEntry entry in ReadDirectoryOrEmpty(folder))
		{
			if (NamePolicy.NamesAreEqual(entry.Name, name))
				return entry;
		}

		return null;
	}

	private FileTreeEntry? FindEntryOnDisk(string folder, string name)
	{
		try
		{
			bool isFolder = (_fileSystem.GetAttributes(Combine(folder, name)) & FileAttributes.Directory) != 0;
			string path = _fileSystem.GetPathOnDisk(folder, name);

			return new FileTreeEntry(path, Path.GetFileName(path), isFolder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	// The items and every folder above them, by the text of their paths and by where the links on the way lead.
	private HashSet<string> GetPlacesWithItems(List<string> items)
	{
		HashSet<string> places = new(NamePolicy.PathComparison.Comparer);

		foreach (string item in items.Concat(items.Select(GetFinalPath)))
		{
			string? place = item;

			while (place is not null && places.Add(place))
				place = Path.GetDirectoryName(place);
		}

		return places;
	}

	// An item below another item of the list moves, copies or deletes with it, so only the roots of the list take a step.
	private List<string> GetRoots(IReadOnlyList<string> paths)
	{
		StringComparer comparer = NamePolicy.PathComparison.Comparer;
		string[] listed = [.. paths.Select(LocalPath.Normalize).Distinct(comparer)];
		HashSet<string> known = new(listed, comparer);

		return [.. listed.Where(path => !HasKnownFolder(path))];

		bool HasKnownFolder(string path)
		{
			for (string? folder = Path.GetDirectoryName(path); folder is not null; folder = Path.GetDirectoryName(folder))
			{
				if (known.Contains(folder))
					return true;
			}

			return false;
		}
	}
}

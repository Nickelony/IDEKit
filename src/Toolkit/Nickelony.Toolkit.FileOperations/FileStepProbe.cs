namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Finds what keeps the steps of an undo or a redo from running, and changes nothing.
/// </summary>
/// <remarks>
/// Each step is judged by what the changes before it leave: those of a <see cref="FileForecast"/> and the steps before it,
/// because a step can need what an earlier one makes, such as the temporary name of a rename that only changes the case.
/// What such a change brings or writes is not judged, so a run asks once more when they ran.
/// </remarks>
internal sealed class FileStepProbe(
	IWritableFileTreeFileSystem fileSystem,
	IFileTrash? trash,
	LocalPathComparisonPolicy pathComparison,
	FileOperationMessages messages
)
{
	/// <summary>Foresees what some steps leave.</summary>
	/// <param name="files">What the changes before the first step leave.</param>
	/// <param name="steps">The steps in the order in which they will run.</param>
	internal FileForecast Foresee(FileForecast files, IReadOnlyList<FileOperationStep> steps) => steps.Aggregate(files, Foresee);

	/// <summary>Finds each issue of the steps, in their order.</summary>
	/// <param name="steps">The steps in the order in which they will run.</param>
	/// <param name="files">What the changes before the first step leave.</param>
	internal IEnumerable<FileStepIssue> FindIssues(IReadOnlyList<FileOperationStep> steps, FileForecast files)
	{
		foreach (FileOperationStep step in steps)
		{
			foreach (FileStepIssue issue in step.Kind == FileOperationStepKind.Delete ? FindDeleteIssues(step, files) : FindPlaceIssues(step, files))
				yield return issue;

			files = Foresee(files, step);
		}
	}

	/// <summary>
	/// Finds an item that the system would not let the steps move or delete, or a place in a folder that would not take one.
	/// </summary>
	/// <param name="steps">The steps in the order in which they will run.</param>
	/// <param name="files">What the changes before the first step leave.</param>
	/// <remarks>
	/// The steps before one that is refused are done by then, and so are the entries of the group before it, so a check asks
	/// for all of them first. It costs more than <see cref="FindIssues"/>, because the system opens every item for it.
	/// </remarks>
	internal FileStepIssue? FindHeld(IReadOnlyList<FileOperationStep> steps, FileForecast files)
	{
		foreach (FileOperationStep step in steps)
		{
			string? taken = step.Kind switch
			{
				FileOperationStepKind.Delete => step.TargetPath,
				FileOperationStepKind.Move => step.SourcePath,
				_ => null,
			};

			// The place is asked for where its folder is now, so one in a folder that an earlier step moves counts too.
			string? place =
				step.Kind != FileOperationStepKind.Delete
				&& Path.GetDirectoryName(step.TargetPath) is { } folder
				&& files.Find(folder)?.DiskPath is { } diskFolder
					? Path.Join(diskFolder, Path.GetFileName(step.TargetPath))
					: null;

			foreach (string? path in (string?[])[taken is null ? null : files.Find(taken)?.DiskPath, place])
			{
				if (path is not null && fileSystem.FindHeldItem(path) is { } held)
					return InTheWay(messages.ItemHeldFormat, held);
			}

			files = Foresee(files, step);
		}

		return null;
	}

	/// <summary>
	/// Reads the original of each copy that the steps delete, with <see langword="null"/> for one that no longer gives the
	/// copy.
	/// </summary>
	/// <param name="steps">The steps, of which only those of an undo delete a copy.</param>
	internal IReadOnlyList<(string SourcePath, CopiedContent? Content)> CaptureSources(IReadOnlyList<FileOperationStep> steps) =>
	[
		.. from step in steps
		   where step is { Kind: FileOperationStepKind.Delete, Copied: not null }
		   select (step.Copied.SourcePath, step.Copied.CaptureForAnotherCopy(fileSystem, step.TargetPath)),
	];

	/// <summary>Finds an original that no longer gives the copy that an undo deleted.</summary>
	/// <param name="sources">The originals as <see cref="CaptureSources"/> read them.</param>
	internal FileStepIssue? FindChangedSource(IReadOnlyList<(string SourcePath, CopiedContent? Content)> sources)
	{
		foreach ((string path, CopiedContent? content) in sources)
		{
			if (content?.IsUnchanged(fileSystem) != true)
				return InTheWay(messages.CopyChangedFormat, path);
		}

		return null;
	}

	private FileForecast Foresee(FileForecast files, FileOperationStep step)
	{
		return step switch
		{
			{ Kind: FileOperationStepKind.CreateFolder } => files.AfterCreate(step.TargetPath, text: null),
			{ Kind: FileOperationStepKind.CreateFile } => files.AfterCreate(step.TargetPath, text: string.Empty),
			{ Kind: FileOperationStepKind.Move, SourcePath: { } source } => files.AfterMove(source, step.TargetPath),
			{ Kind: FileOperationStepKind.Delete } => files.AfterDelete(step.TargetPath),
			{ Kind: FileOperationStepKind.Restore, TrashToken: { } token } => files.AfterReturn(step.TargetPath, trash?.FindPath(token)),
			_ => files.AfterReturn(step.TargetPath),
		};
	}

	private IEnumerable<FileStepIssue> FindDeleteIssues(FileOperationStep step, FileForecast files)
	{
		if (files.WillExist(step.TargetPath, Exists) == false)
			return [Gone(messages.ItemGoneFormat, step.TargetPath)];

		return FindLosses(step, files);
	}

	private IEnumerable<FileStepIssue> FindPlaceIssues(FileOperationStep step, FileForecast files)
	{
		string target = step.TargetPath;
		string? folder = Path.GetDirectoryName(target);

		if (step.SourcePath is { } source && files.WillExist(source, Exists) == false)
			yield return Gone(messages.ItemGoneFormat, source);

		if (step.Kind == FileOperationStepKind.Restore && !IsInTrash(step))
			yield return Gone(messages.GoneFromTrashFormat, target, step.TrashToken is { } token ? trash?.FindPath(token) : null);

		if (!pathComparison.Comparer.Equals(step.SourcePath, target) && files.WillExist(target, Exists) == true)
			yield return InTheWay(messages.AlreadyExistsFormat, target);

		if (folder is not null && files.WillExist(folder, Exists) == false)
			yield return InTheWay(messages.FolderGoneFormat, folder);
	}

	// A step that deletes what the operation made must not take the work of somebody else with it, nor stop in the middle because of it.
	private IReadOnlyList<FileStepIssue> FindLosses(FileOperationStep step, FileForecast files)
	{
		try
		{
			return step switch
			{
				{ Copied: { } copied } =>
				[
					.. copied
						.FindForeign(fileSystem, files, step.TargetPath)
						.Select(foreign => InTheWay(messages.CopyChangedFormat, step.TargetPath) with { Path = foreign.Path, State = foreign.State }),
				],

				{ OnlyIfEmpty: true } => FindContent(step.TargetPath, files),
				_ => [],
			};
		}
		catch (Exception exception)
		{
			return [new FileStepIssue(UndoReadiness.Blocked(exception.Message), step.TargetPath)];
		}
	}

	private IReadOnlyList<FileStepIssue> FindContent(string path, FileForecast files)
	{
		if (files.Find(path) is not { DiskPath: { } diskPath, SavedText: var text } file)
			return [];

		bool isFolder = fileSystem.DirectoryExists(diskPath);

		// A link that took the place of the empty item is what somebody else made, and what its target holds says nothing about it.
		if (CopiedContent.IsLink(fileSystem, diskPath))
			return [InTheWay(isFolder ? messages.FolderNotEmptyFormat : messages.FileNotEmptyFormat, path)];

		if (isFolder)
		{
			return
			[
				.. files
					.ListEntries(path, fileSystem.ReadEntryPaths)
					.Select(entry => InTheWay(messages.FolderNotEmptyFormat, path) with { Path = entry }),
			];
		}

		bool isEmpty = text is null ? fileSystem.GetFileLength(diskPath) == 0 : text.Length == 0;

		// The user saves the text of an open document, so an undo that empties one leaves the file as it is.
		string format = file is { Text.Length: 0, SavedText: null } ? messages.FileOnlyEmptyInDocumentFormat : messages.FileNotEmptyFormat;

		return isEmpty ? [] : [InTheWay(format, path) with { State = FileState.Read(fileSystem, diskPath) }];
	}

	private bool Exists(string path) => fileSystem.FileExists(path) || fileSystem.DirectoryExists(path);

	private bool IsInTrash(FileOperationStep step) => trash is not null && step.TrashToken is { } token && trash.CanRestore(token);

	// A drive or a share that is away for a moment takes no item with it, so its items are not gone for good.
	private FileStepIssue Gone(string format, string path, string? place = null) =>
		Path.GetPathRoot(place ?? path) is { Length: > 0 } drive && !fileSystem.DirectoryExists(drive)
			? new(UndoReadiness.Blocked(FileOperationMessages.Format(messages.FolderGoneFormat, drive)), path)
			: new(UndoReadiness.Obsolete(FileOperationMessages.Format(format, Path.GetFileName(path))), path);

	private static FileStepIssue InTheWay(string format, string path) =>
		new(UndoReadiness.Blocked(FileOperationMessages.Format(format, Path.GetFileName(path))), path);
}

using System.Globalization;

namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// The rules of a file tree: which items can be renamed and dragged, what a drop does with them, and how a typed name
/// is checked.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A drop on a folder lands in it, a drop on a file goes to its folder, and a drop on empty space goes
/// to the root folder; a segment of a compact row takes its own folder.
/// </description>
/// </item>
/// <item>
/// <description>
/// A drag inside the tree moves, and files dragged from outside the hub, such as from a file manager, copy.
/// The copy key of the coordinator options turns a move into a copy; a move into the folder that holds
/// the items is refused. A host sets <see cref="ConfirmMoveAsync"/> to ask before a move.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host sets <see cref="ConfirmRenameAsync"/> to ask before a rename that the user committed.
/// </description>
/// </item>
/// <item>
/// <description>
/// The work goes through the <see cref="FileOperationService"/>, so the undo history, the host's participants
/// and the conflict resolver apply to a drop as to a menu command.
/// </description>
/// </item>
/// <item>
/// <description>Files dragged from outside the hub and items of another file tree can be dropped as well.</description>
/// </item>
/// <item>
/// <description>
/// The hints and the rejections of a drop and the reasons of a refused edit come from the
/// <see cref="FileOperationService.Messages"/> of the service.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class FileTreePolicy : ITreeListEditPolicy<FileTreeItem, string>, IDropPolicy, IDragSourcePolicy
{
	private static readonly TimeSpan s_listingLifetime = TimeSpan.FromSeconds(2);

	private readonly FileOperationService _service;
	private readonly FileTreeSource _source;

	// The check of a typed name runs on every key on the UI thread, so it reads a folder once for a few seconds; a commit starts a new one.
	private FileOperationPlanner _namePlanner;

	/// <summary>Creates a policy that plans and runs the operations of the tree through the service.</summary>
	/// <param name="service">The service that plans and runs the operations.</param>
	/// <param name="source">The source of the tree, which names the root folder.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="service"/> or <paramref name="source"/> is <see langword="null"/>.
	/// </exception>
	public FileTreePolicy(FileOperationService service, FileTreeSource source)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(source);

		_service = service;
		_source = source;
		_namePlanner = service.Planner.WithListingCache(s_listingLifetime);
	}

	/// <summary>The kind of items the tree holds, which a target tree reads to tell a file from another item.</summary>
	public string SourceKind => "files";

	/// <summary>
	/// Asks whether a drag may move its items, or is <see langword="null"/> to move without asking;
	/// <see langword="false"/> cancels the drop and changes nothing.
	/// </summary>
	/// <remarks>
	/// The question covers a drag within the tree or between the trees of one hub. It runs once for each drop,
	/// on the thread of the tree and after the drop returned to the system, so it may show a dialog. A copy never asks,
	/// and neither does a move that comes from another application, because that application deletes its originals
	/// once the drop reports a move, so a refusal afterwards would lose them. A host that lets the user stop
	/// the question answers <see langword="true"/> without asking, and keeps that choice in its settings. The paste of cut
	/// files asks through <see cref="FileClipboardService.ConfirmMoveAsync"/>, so a host that asks for both sets the same
	/// delegate on both.
	/// </remarks>
	public Func<FileMoveRequest, CancellationToken, Task<bool>>? ConfirmMoveAsync { get; init; }

	/// <summary>
	/// Asks whether a rename may run, or is <see langword="null"/> to rename without asking;
	/// <see langword="false"/> rejects the commit and changes nothing.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The question runs once for each commit of a rename, on the thread of the tree and after the typed name passed the
	/// check and before the rename starts, so it may show a dialog. A refusal ends the commit as
	/// <see cref="TreeListEditOutcome.Rejected"/> with <see cref="FileOperationMessages.OperationCanceled"/> as the issue, and
	/// the tree keeps the name as it was. A creation never asks.
	/// </para>
	/// <para>
	/// A host that lets the user stop the question answers <see langword="true"/> without asking, and keeps that choice in
	/// its settings.
	/// </para>
	/// </remarks>
	public Func<FileRenameRequest, CancellationToken, Task<bool>>? ConfirmRenameAsync { get; init; }

	/// <inheritdoc/>
	public bool CanRename(FileTreeItem item)
	{
		ArgumentNullException.ThrowIfNull(item);
		return !item.IsReadOnly && !_source.KeyComparer.Equals(item.FilePath, _source.RootFolderPath);
	}

	/// <inheritdoc/>
	public TreeListEditIssue? Validate(TreeListEditRequest<FileTreeItem, string> request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Text);

		if (request.Text.Length == 0)
			return null;

		FileOperationPlanner planner = Volatile.Read(ref _namePlanner);

		FileOperationPlan plan =
			request.Kind == TreeListEditKind.Rename && request.Item is { } item
				? planner.PlanRename(item.FilePath, request.Text)
				: planner.PlanCreate(GetParentFolder(request), request.Text, request.IsContainer);

		return plan.Issue is { } issue ? ToEditIssue(issue) : null;
	}

	/// <inheritdoc/>
	public async Task<TreeListEditResult> CommitAsync(TreeListEditRequest<FileTreeItem, string> request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Text);

		if (
			request is { Kind: TreeListEditKind.Rename, Item: { } renamed }
			&& ConfirmRenameAsync is { } confirmAsync
			&& !await confirmAsync(new FileRenameRequest(renamed.FilePath, request.Text), cancellationToken).ConfigureAwait(false)
		)
		{
			return TreeListEditResult.Rejected(new TreeListEditIssue(TreeListEditSeverity.Error, _service.Messages.OperationCanceled));
		}

		FileOperationResult result =
			request.Kind == TreeListEditKind.Rename && request.Item is { } item
				? await _service.RenameAsync(item.FilePath, request.Text, cancellationToken: cancellationToken).ConfigureAwait(false)
				: await _service
					.CreateAsync(
						parentFolderPath: GetParentFolder(request),
						rawInput: request.Text,
						isFolder: request.IsContainer,
						cancellationToken: cancellationToken
					)
					.ConfigureAwait(false);

		ForgetListings();

		if (result.Outcome == FileOperationOutcome.Completed)
			return result.CreatedPaths.Count > 0 ? TreeListEditResult.Committed(result.CreatedPaths[0]) : TreeListEditResult.CommittedWithoutKey();

		TreeListEditIssue issue = new(TreeListEditSeverity.Error, result.Message ?? _service.Messages.OperationIncomplete);
		return result.Outcome == FileOperationOutcome.Refused ? TreeListEditResult.Rejected(issue) : TreeListEditResult.Failed(issue);
	}

	/// <inheritdoc/>
	public IReadOnlyList<object> GetItems(DragSourceRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Items);

		return request.Items;
	}

	/// <inheritdoc/>
	public TransferEffects GetAllowedEffects(IReadOnlyList<object> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		return items.OfType<FileTreeItem>().Any(item => item.IsReadOnly) ? TransferEffects.Copy : TransferEffects.Move | TransferEffects.Copy;
	}

	/// <inheritdoc/>
	public string? GetDragLabel(IReadOnlyList<object> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		return null;
	}

	/// <inheritdoc/>
	public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		return [.. items.OfType<FileTreeItem>().Select(item => item.FilePath)];
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A file tree has nothing to do when a drag ends: the service and the watcher reload the folders that changed.
	/// </remarks>
	public void OnDragCompleted(DragSession session, TransferResult result)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(result);
	}

	/// <inheritdoc/>
	public DropDecision Decide(DropRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Payload);

		string? target = GetDestinationFolder(request);
		IReadOnlyList<string> paths = GetPaths(request.Payload);

		if (target is null || paths.Count == 0)
			return DropDecision.Reject();

		TransferEffects preferred = request.Payload.IsExternal ? TransferEffects.Copy : TransferEffects.Move;

		TransferEffects effect = TransferEffectResolver.Resolve(
			allowed: request.AllowedEffects & (TransferEffects.Move | TransferEffects.Copy),
			modifiers: request.Modifiers,
			preferred,
			options: request.Options
		);

		if (effect == TransferEffects.None)
			return DropDecision.Reject();

		FileOperationMessages messages = _service.Messages;

		// The planner refuses a folder dropped into itself too, but only after the drop, so the hover says it first.
		if (paths.Any(path => IsSameOrAncestor(path, target)))
			return DropDecision.Reject(messages.DropIntoItself);

		if (effect == TransferEffects.Move && paths.All(path => _source.KeyComparer.Equals(Path.GetDirectoryName(path) ?? string.Empty, target)))
			return DropDecision.Reject(messages.DropIntoSameFolder);

		string what = paths.Count == 1 ? Path.GetFileName(paths[0]) : messages.ItemCountFormat.Format(paths.Count, CultureInfo.CurrentCulture);
		string folder = Path.GetFileName(target) is { Length: > 0 } name ? name : target;
		string hintFormat = effect == TransferEffects.Copy ? messages.CopyHintFormat : messages.MoveHintFormat;

		return DropDecision.Accept(effect) with
		{
			Hint = string.Format(CultureInfo.CurrentCulture, hintFormat, what, folder),
			ExpandTarget = true,
		};
	}

	/// <inheritdoc/>
	public async Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Payload);
		ArgumentNullException.ThrowIfNull(decision);

		string target = GetDestinationFolder(request) ?? _source.RootFolderPath;
		IReadOnlyList<string> sources = GetPaths(request.Payload);

		Func<FileMoveRequest, CancellationToken, Task<bool>>? confirmAsync =
			decision.Effect == TransferEffects.Move && !request.Payload.IsExternal ? ConfirmMoveAsync : null;

		// The conflict question of the service follows the move question, so the drop stays on the context that the coordinator awaits it on.
		if (confirmAsync is not null && !await confirmAsync(new FileMoveRequest(sources, target), cancellationToken).ConfigureAwait(true))
			return TransferResult.Canceled();

		FileOperationResult result = await _service
			.TransferAsync(
				sourcePaths: sources,
				destinationFolderPath: target,
				mode: decision.Effect == TransferEffects.Copy ? FileTransferMode.Copy : FileTransferMode.Move,
				cancellationToken: cancellationToken
			)
			.ConfigureAwait(false);

		object[] arrived = [.. result.CreatedPaths];

		ForgetListings();

		return result.Outcome switch
		{
			FileOperationOutcome.Completed => TransferResult.Completed(decision.Effect, arrived),
			FileOperationOutcome.Partial => TransferResult.Partial(decision.Effect, arrived, result.Message ?? _service.Messages.TransferPartial),
			FileOperationOutcome.Canceled => TransferResult.Canceled(),
			_ => TransferResult.Failed(result.Message ?? _service.Messages.OperationIncomplete),
		};
	}

	private bool IsSameOrAncestor(string path, string folder)
	{
		return LocalPath.TryNormalize(path, out string normalizedPath)
			&& LocalPath.TryNormalize(folder, out string normalizedFolder)
			&& LocalPath.IsFolderOrDescendant(normalizedFolder, normalizedPath, _service.Planner.NamePolicy.PathComparison);
	}

	private static TreeListEditIssue ToEditIssue(FileOperationIssue issue) =>
		new(issue.Severity == FileOperationSeverity.Error ? TreeListEditSeverity.Error : TreeListEditSeverity.Warning, issue.Message);

	// The disk changed, so the folders that the name check remembered are old.
	private void ForgetListings() => Volatile.Write(ref _namePlanner, _service.Planner.WithListingCache(s_listingLifetime));

	private string GetParentFolder(TreeListEditRequest<FileTreeItem, string> request)
	{
		if (!request.HasItem || request.Item is not { } parent)
			return _source.RootFolderPath;

		return parent.IsDirectory ? parent.FilePath : Path.GetDirectoryName(parent.FilePath) ?? _source.RootFolderPath;
	}

	private string? GetDestinationFolder(DropRequest request)
	{
		if (request.Position.IsRoot)
			return _source.RootFolderPath;

		if (!request.TryGetTargetItem(out FileTreeItem? item))
			return null;

		if (item.IsDirectory)
			return item.GetSegmentPath(request.Position.SegmentIndex);

		return item.NestedItems.Count > 0 ? Path.GetDirectoryName(item.FilePath) : null;
	}

	private static IReadOnlyList<string> GetPaths(DragPayload payload)
	{
		if (payload.TryGetItems(out IReadOnlyList<FileTreeItem> items))
			return [.. items.Select(item => item.FilePath)];

		return [.. payload.FilePaths.Where(file => LocalPath.TryNormalize(file, out _)).Select(LocalPath.Normalize)];
	}
}

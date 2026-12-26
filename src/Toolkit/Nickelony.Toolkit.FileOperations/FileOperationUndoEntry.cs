namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The undo entry of a file operation: the inverse steps revert it, and the original steps do it again.
/// </summary>
/// <remarks>
/// <para>
/// The check answers <see cref="UndoReadiness.Obsolete"/> for an item that is gone while no operation runs, and
/// <see cref="UndoReadiness.Blocked"/> for a path that exists, an item that another program uses or a copy that changed,
/// because the user can still put that right.
/// <list type="bullet">
/// <item>
/// <description>
/// The undo of a copy deletes the copy, so it is blocked once the copy holds what its source did not give it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The undo of a creation deletes the item, so it is blocked while the item holds something that its step did not leave
/// there.
/// </description>
/// </item>
/// <item>
/// <description>
/// The undo of a delete into the trash restores the item, so it is obsolete once the trash lost it.
/// </description>
/// </item>
/// <item>
/// <description>
/// A redo of that delete moves it to the trash again and takes the token it gets as the one to restore from.
/// </description>
/// </item>
/// </list>
/// </para>
/// <para>
/// A redo copies its source as it is then. When a later entry stops an undo, the same call only has to bring back the copy
/// that the undo deleted, so it is refused once the source gives another one, and the history reports a failure.
/// </para>
/// <para>
/// All checks of a step run before its first entry does, so a check judges the disk as the entries before this one will
/// leave it, which a <see cref="FileForecast"/> tells. An entry of another kind can tell nothing. In a group, this entry
/// therefore notes what will be in its way when the step ends (<see cref="NoteStepEnd"/>): that belongs to the step, and
/// such an entry may put it right. Every run checks again right before its first change.
/// </para>
/// <para>
/// A run that was canceled before its first step ends as a cancellation, one whose first step was refused
/// or failed ends as a refusal, and one that stopped after a step ends as a failure, so the history sets a barrier
/// only when the disk was changed halfway. A first step that failed leaves the disk as it was, except the delete
/// of a folder that fails halfway, which the undo of a copy runs and cannot roll back.
/// </para>
/// </remarks>
internal sealed class FileOperationUndoEntry : IUndoEntry, IForeseeableFileChange, IDisposable
{
	private readonly FileOperationPlan _forward;

	private readonly FileOperationRunner _runner;
	private readonly FileStepProbe _probe;
	private readonly UndoTracker _tracker;
	private readonly Action<FileOperationResult> _changed;
	private readonly FileOperationEntryTracker _entries;
	private readonly bool _isInGroup;
	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly FileOperationMessages _messages;

	private FileOperationPlan _inverse;

	// What was in the way of the next undo or redo when the step of a group ended, or null while it has not ended.
	private HashSet<FileStepIssue>? _ownIssues;

	// Whether the entry ran in a run that has not ended, so the next call takes that back. After that call, everything is as before the run.
	private bool _isBackNext;

	// The originals of the copies that the last undo deleted.
	private IReadOnlyList<(string SourcePath, CopiedContent? Content)> _sources = [];

	/// <param name="forward">The steps that ran, which a redo runs again.</param>
	/// <param name="inverse">The steps that take them back.</param>
	/// <param name="runner">The runner of the service.</param>
	/// <param name="probe">Finds what keeps the steps from running.</param>
	/// <param name="tracker">The tracker of the history, which tells what runs before this entry.</param>
	/// <param name="changed">Receives the result of each undo and redo.</param>
	/// <param name="entries">The tracker that tells when a step ended.</param>
	/// <param name="isInGroup">Whether entries of others can be in the same step.</param>
	/// <param name="pathComparison">The policy that compares the paths.</param>
	/// <param name="places">What the steps change.</param>
	/// <param name="messages">The texts of the refusals.</param>
	internal FileOperationUndoEntry(
		FileOperationPlan forward,
		FileOperationPlan inverse,
		FileOperationRunner runner,
		FileStepProbe probe,
		UndoTracker tracker,
		Action<FileOperationResult> changed,
		FileOperationEntryTracker entries,
		bool isInGroup,
		LocalPathComparisonPolicy pathComparison,
		UndoPlaces places,
		FileOperationMessages messages
	)
	{
		_forward = forward;
		_inverse = inverse;
		_runner = runner;
		_probe = probe;
		_tracker = tracker;
		_changed = changed;
		_entries = entries;
		_isInGroup = isInGroup;
		_pathComparison = pathComparison;
		_messages = messages;

		Places = places;
		AwaitStepEnd();
	}

	public string Description => _forward.Label;

	public string? Author { get; init; }

	public UndoPlaces Places { get; }

	public bool ChecksContent => true;

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) =>
		new(Task.Run(() => FindUndoReadinessAsync(cancellationToken), cancellationToken));

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) =>
		new(Task.Run(() => FindRedoReadinessAsync(cancellationToken), cancellationToken));

	public async ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		await RunAsync(_inverse, whileHeld: null, cancellationToken).ConfigureAwait(false);
		_isBackNext = !_isBackNext;
		AwaitStepEnd();
	}

	public async ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		await RunAsync(_forward, whileHeld: NoteRedo, cancellationToken).ConfigureAwait(false);
		_isBackNext = !_isBackNext;
		AwaitStepEnd();
	}

	public FileForecast Foresee(FileForecast files, bool isRedo) => _probe.Foresee(files, GetSteps(isRedo));

	public void Dispose() => _entries.Remove(this);

	/// <summary>
	/// Notes the state of the disk once the step of the entry was recorded, undone or redone as a whole.
	/// </summary>
	/// <param name="isUndone">Whether the step was undone, so a redo comes next.</param>
	/// <param name="files">What the operations of the step that run before this one next leave.</param>
	internal void NoteStepEnd(bool isUndone, FileForecast files)
	{
		_isBackNext = false;
		_sources = [];

		// The issues are for the check beside an entry of another kind, and to find them reads a whole folder.
		if (_isInGroup)
			_ownIssues = [.. _probe.FindIssues(GetSteps(isRedo: isUndone), files)];
	}

	private IReadOnlyList<FileOperationStep> GetSteps(bool isRedo) => (isRedo ? _forward : _inverse).Steps;

	private void AwaitStepEnd()
	{
		_ownIssues = null;
		_entries.Add(this);
	}

	// The undo reverts the steps as they ran this time: a redone copy is a new set of files, and the trash gave a redone delete another token.
	private void NoteRedo(FileOperationResult result)
	{
		if (result.Outcome == FileOperationOutcome.Completed && FileOperationPlanner.CreateInverse(_forward.Label, result.CompletedSteps, _messages) is { } inverse)
			_inverse = inverse;
	}

	// An item that is gone while an operation runs can be gone because of it, and the undo of that operation brings the item back. The history
	// learns of the operation before the run ends, so once no run is in progress, it knows whether a change lies over this one.
	private async Task<UndoReadiness> FindUndoReadinessAsync(CancellationToken cancellationToken)
	{
		UndoReadiness readiness = await CheckAsync(isRedo: false, cancellationToken).ConfigureAwait(false);
		return _runner.IsRunning ? KeepEntry(readiness) : readiness;
	}

	// A path that is taken or gone can be put right, and a refused redo has changed nothing, so the history keeps the step.
	private async Task<UndoReadiness> FindRedoReadinessAsync(CancellationToken cancellationToken) =>
		KeepEntry(await CheckAsync(isRedo: true, cancellationToken).ConfigureAwait(false));

	private static UndoReadiness KeepEntry(UndoReadiness readiness) =>
		readiness is { Kind: UndoReadinessKind.Obsolete, Reason: { } reason } ? UndoReadiness.Blocked(reason) : readiness;

	private async Task<UndoReadiness> CheckAsync(bool isRedo, CancellationToken cancellationToken)
	{
		IReadOnlyList<FileOperationStep> steps = GetSteps(isRedo);
		IReadOnlyList<IUndoEntry> ahead = _tracker.EntriesAhead;
		FileForecast files = FileForecast.Of(ahead, isRedo, _pathComparison);
		IEnumerable<FileStepIssue> issues = _probe.FindIssues(steps, files);

		bool isForeseen = ahead.All(entry => entry is IForeseeableFileChange);

		if (!isForeseen)
			issues = _ownIssues is { } own ? issues.Where(issue => !own.Contains(issue)) : [];

		UndoReadiness readiness = Judge(steps, files, issues);

		if (!isForeseen || readiness.Kind != UndoReadinessKind.Ready)
			return readiness;

		// A participant that refuses only when the step runs would stop the undo after other steps ran.
		foreach (FileOperationStep step in steps)
		{
			if (await _runner.FindRefusalAsync(step, files, cancellationToken).ConfigureAwait(false) is { } refusal)
				return UndoReadiness.Blocked(refusal);

			files = _probe.Foresee(files, [step]);
		}

		return readiness;
	}

	// What is gone for good says more than what somebody can put right, and both say more than an item in use.
	private UndoReadiness Judge(IReadOnlyList<FileOperationStep> steps, FileForecast files, IEnumerable<FileStepIssue> issues)
	{
		UndoReadiness? blocked = null;

		foreach (FileStepIssue issue in issues)
		{
			if (issue.Readiness.Kind == UndoReadinessKind.Obsolete)
				return issue.Readiness;

			blocked ??= issue.Readiness;
		}

		return blocked
			?? _probe.FindHeld(steps, files)?.Readiness
			?? (_isBackNext ? _probe.FindChangedSource(_sources)?.Readiness : null)
			?? UndoReadiness.Ready;
	}

	// The run in front of this one may have changed what the check of the history read, such as a file that it moved into a copy, so the check is
	// made again once the run is held. The entries before this one ran by then, so nothing is left that one of them would put right.
	private void PrepareSteps(FileOperationPlan plan)
	{
		FileForecast nothingAhead = new(_pathComparison);

		if (Judge(plan.Steps, nothingAhead, _probe.FindIssues(plan.Steps, nothingAhead)) is { Kind: not UndoReadinessKind.Ready } refusal)
			throw new UndoRefusedException(refusal);

		_sources = _probe.CaptureSources(plan.Steps);
	}

	private async Task RunAsync(FileOperationPlan plan, Action<FileOperationResult>? whileHeld, CancellationToken cancellationToken)
	{
		// An undo or a redo that a participant of the same service waits for would wait for the run that waits for it, so the history is told
		// to keep the entry, as it is for any refusal before a change.
		if (_runner.IsInsideRun)
			throw new UndoRefusedException(UndoReadiness.Blocked(FileOperationRunner.ReentryMessage));

		FileOperationResult result = await _runner
			.RunAsync(plan, cancellationToken, whileHeld, beforeSteps: () => PrepareSteps(plan))
			.ConfigureAwait(false);

		_changed(result);

		string message = result.Message ?? FileOperationMessages.Format(_messages.OperationFailedFormat, plan.Label);

		switch (result.Outcome)
		{
			case FileOperationOutcome.Completed:
				return;

			case FileOperationOutcome.Canceled:
				throw new OperationCanceledException(cancellationToken);

			case FileOperationOutcome.Refused or FileOperationOutcome.Failed:
				throw new UndoRefusedException(UndoReadiness.Blocked(message));

			default:
				throw new IOException(message);
		}
	}
}

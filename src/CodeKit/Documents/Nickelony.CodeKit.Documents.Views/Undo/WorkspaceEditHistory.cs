using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.Documents.Views.Undo;

/// <summary>Applies language-server edits and takes one back across every file it changed, renames and created files included.</summary>
/// <remarks>
/// <para>
/// A step is the workspace edits applied while a scope from <see cref="BeginStep"/> is open, or one edit applied with no scope. An undo takes
/// back the newest step only, and only while every file is as the step left it: a file that was typed in, saved with other text, renamed or deleted
/// since refuses the undo with a reason and changes nothing. A step whose edit deleted or overwrote a file refuses too, because the undo cannot bring
/// that content back. Redo is the host applying the edit again.
/// </para>
/// <para>
/// A host that runs commands passes <see cref="BeginStep"/> to the undo scope factory of its command runner, so a command that applies several
/// edits is one step. When scopes overlap, an apply belongs to the scope opened last. The history is safe to call from any thread, and it raises
/// <see cref="Changed"/> on the thread that changed it.
/// </para>
/// </remarks>
public sealed class WorkspaceEditHistory
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly WorkspaceEditApplierOptions _applierOptions;
	private readonly int _maxSteps;
	private readonly object _syncRoot = new();
	private readonly List<WorkspaceEditStep> _steps = [];
	private readonly List<StepScope> _openScopes = [];

	private int _isUndoing;

	/// <param name="coordinator">The coordinator whose store holds the documents and whose views follow every change.</param>
	/// <param name="applierOptions">The options of the applier that applies the edits, or <see langword="null"/> for the defaults.</param>
	/// <param name="options">The history choices, or <see langword="null"/> for <see cref="WorkspaceEditHistoryOptions.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	public WorkspaceEditHistory(
		IDocumentViewCoordinator coordinator,
		WorkspaceEditApplierOptions? applierOptions = null,
		WorkspaceEditHistoryOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		_coordinator = coordinator;
		_applierOptions = applierOptions ?? WorkspaceEditApplierOptions.Default;
		_maxSteps = (options ?? WorkspaceEditHistoryOptions.Default).MaxSteps;
	}

	/// <summary>Raised after a step joined the history or an undo took one out of it, so a command surface refreshes its availability.</summary>
	public event EventHandler? Changed;

	/// <summary>Whether the history holds a step to undo, which the step itself may still refuse.</summary>
	public bool CanUndo
	{
		get
		{
			lock (_syncRoot)
				return _steps.Count > 0;
		}
	}

	/// <summary>The title of the step that an undo takes back, or <see langword="null"/> when the history is empty.</summary>
	public string? UndoTitle
	{
		get
		{
			lock (_syncRoot)
				return _steps.Count > 0 ? _steps[^1].Title : null;
		}
	}

	/// <summary>Opens a step that the workspace edits applied until the scope is disposed belong to.</summary>
	/// <param name="title">The title of the step, such as the title of the command.</param>
	/// <returns>The scope, which a command runner disposes when the command ends.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="title"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A scope in which no edit changed anything adds no step.
	/// </remarks>
	public IDisposable BeginStep(string title)
	{
		ArgumentNullException.ThrowIfNull(title);

		var scope = new StepScope(this, new WorkspaceEditStep(title));

		lock (_syncRoot)
			_openScopes.Add(scope);

		return scope;
	}

	/// <summary>Applies an edit through a <see cref="WorkspaceEditApplier"/> and records what it changed in the open step.</summary>
	/// <param name="edit">The edit a language-server provider returned.</param>
	/// <param name="cancellationToken">A token that can cancel the apply.</param>
	/// <returns>The result of the applier, whose rules for the plan, the replacement and the file operations apply here.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="edit"/> is <see langword="null"/>.</exception>
	public async Task<WorkspaceEditApplyResult> ApplyAsync(WorkspaceEdit edit, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(edit);

		StepScope? scope;

		lock (_syncRoot)
			scope = _openScopes.Count > 0 ? _openScopes[^1] : null;

		WorkspaceEditStep step = scope?.Step ?? new WorkspaceEditStep("Workspace edit");
		var observer = new WorkspaceEditStepObserver(step, _coordinator.Documents.Options.DocumentIdentity.Comparer);

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(_coordinator, _applierOptions, observer)
			.ApplyAsync(edit, cancellationToken)
			.ConfigureAwait(false);

		if (scope is null)
			Push(step);

		return result;
	}

	/// <summary>Takes back the newest step across every file it changed.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo between two changes.</param>
	/// <returns>How the undo ended, with the reason when a file is not as the step left it; a call during another undo changes nothing.</returns>
	/// <exception cref="ObjectDisposedException">The coordinator was stopped or disposed.</exception>
	/// <remarks>
	/// A refused undo leaves the step in the history, so it is available again once the files are as the step left them. Edits that the user types
	/// in an editor are the editor's own undo steps, and an undo of one of them in a file that a step changed refuses the step.
	/// </remarks>
	public async Task<WorkspaceEditUndoResult> UndoAsync(CancellationToken cancellationToken = default)
	{
		if (Interlocked.CompareExchange(ref _isUndoing, 1, 0) != 0)
			return new WorkspaceEditUndoResult(WorkspaceEditUndoOutcome.OperationInProgress);

		try
		{
			return await UndoNewestAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			Volatile.Write(ref _isUndoing, 0);
		}
	}

	/// <summary>Forgets every step, as a host does when it closes the folder the steps belong to.</summary>
	public void Clear()
	{
		lock (_syncRoot)
		{
			if (_steps.Count == 0)
				return;

			_steps.Clear();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private async Task<WorkspaceEditUndoResult> UndoNewestAsync(CancellationToken cancellationToken)
	{
		WorkspaceEditStep? step;

		lock (_syncRoot)
			step = _steps.Count > 0 ? _steps[^1] : null;

		if (step is null)
			return new WorkspaceEditUndoResult(WorkspaceEditUndoOutcome.NothingToUndo);

		IReadOnlyList<WorkspaceEditAction> actions = step.Capture();
		var runner = new WorkspaceEditUndoRunner(_coordinator, _applierOptions.OpenOptions);

		try
		{
			if (await runner.FindRefusalAsync(actions, cancellationToken).ConfigureAwait(false) is { } reason)
				return new WorkspaceEditUndoResult(WorkspaceEditUndoOutcome.Refused, step.Title, reason) { OpenedDocuments = runner.OpenedDocuments };

			var failure = await runner.UndoAsync(actions, cancellationToken).ConfigureAwait(false);

			Remove(step);

			return failure is null
				? new WorkspaceEditUndoResult(WorkspaceEditUndoOutcome.Undone, step.Title) { OpenedDocuments = runner.OpenedDocuments }
				: new WorkspaceEditUndoResult(WorkspaceEditUndoOutcome.PartiallyUndone, step.Title, Failure: failure) { OpenedDocuments = runner.OpenedDocuments };
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new WorkspaceEditUndoResult(WorkspaceEditUndoOutcome.Canceled, step.Title) { OpenedDocuments = runner.OpenedDocuments };
		}
	}

	private void Push(WorkspaceEditStep step)
	{
		if (step.Actions.Count == 0)
			return;

		lock (_syncRoot)
		{
			_steps.Add(step);

			if (_steps.Count > _maxSteps)
				_steps.RemoveAt(0);
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private void Remove(WorkspaceEditStep step)
	{
		lock (_syncRoot)
		{
			if (!_steps.Remove(step))
				return;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private sealed class StepScope(WorkspaceEditHistory owner, WorkspaceEditStep step) : IDisposable
	{
		private bool _isDisposed;

		internal WorkspaceEditStep Step { get; } = step;

		public void Dispose()
		{
			lock (owner._syncRoot)
			{
				if (_isDisposed)
					return;

				_isDisposed = true;
				_ = owner._openScopes.Remove(this);
			}

			owner.Push(Step);
		}
	}
}

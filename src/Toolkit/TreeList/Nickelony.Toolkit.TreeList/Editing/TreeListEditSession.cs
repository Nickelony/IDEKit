namespace Nickelony.Toolkit.TreeList;

/// <summary>The inline edit of one name: a rename of a row, or the name of a new item on a placeholder row.</summary>
internal sealed class TreeListEditSession<TItem, TKey>
	where TKey : notnull
{
	private readonly ITreeListEditPolicy<TItem, TKey> _policy;
	private readonly TreeListNodeTracker<TItem, TKey> _nodes;
	private readonly Func<TItem, TreeListItemDescriptor> _describe;
	private readonly Func<RowNode<TItem, TKey>, int> _getIndex;

	private RowNode<TItem, TKey>? _node;
	private RowNode<TItem, TKey>? _parent;

	private TreeListEditKind _kind;
	private bool _isContainer;

	private string _original = string.Empty;
	private string _text = string.Empty;

	private NameSelectionMode _selectionMode;
	private TreeListEditIssue? _issue;
	private bool _isCommitting;

	internal TreeListEditSession(
		ITreeListEditPolicy<TItem, TKey> policy,
		TreeListNodeTracker<TItem, TKey> nodes,
		Func<TItem, TreeListItemDescriptor> describe,
		Func<RowNode<TItem, TKey>, int> indexOf
	)
	{
		_policy = policy;
		_nodes = nodes;
		_describe = describe;
		_getIndex = indexOf;
	}

	internal bool IsActive => _node is not null;

	internal TreeListEditState? GetState()
	{
		if (_node is null)
			return null;

		int row = _getIndex(_node);

		if (row < 0)
			return null;

		return new TreeListEditState(
			Kind: _kind,
			RowIndex: row,
			IsContainer: _isContainer,
			Text: _text,
			Selection: NameSelectionOperations.GetRange(_text, _isContainer, _selectionMode)
		)
		{
			Issue = _issue,
		};
	}

	internal bool BeginRename(RowNode<TItem, TKey> node)
	{
		if (node.Kind != TreeListRowKind.Item || !_policy.CanRename(node.Item))
			return false;

		Cancel();

		TreeListItemDescriptor descriptor = _describe(node.Item);

		_node = node;
		_parent = node.Parent;
		_kind = TreeListEditKind.Rename;
		_isContainer = descriptor.IsContainer || node.IsExpandable;
		_original = descriptor.EditText ?? descriptor.Label;
		_text = _original;
		_selectionMode = NameSelectionMode.Stem;
		_issue = null;

		return true;
	}

	internal async Task<bool> BeginCreateAsync(RowNode<TItem, TKey> parent, bool isContainer, CancellationToken cancellationToken)
	{
		Cancel();

		if (!parent.IsRoot)
		{
			// A container that is empty now still takes the new item, so it gains an expander until the source reports the item.
			bool wasExpandable = parent.IsExpandable;

			parent.IsExpandable = true;

			try
			{
				await _nodes.ExpandAsync(parent, cancellationToken).ConfigureAwait(true);
			}
			catch (OperationCanceledException)
			{
				// A canceled call leaves no expander on a folder that had none.
				parent.IsExpandable = wasExpandable;
				throw;
			}
		}

		if (parent.IsDetached || (!parent.AreChildrenLoaded && !parent.IsRoot))
			return false;

		_node = _nodes.InsertPlaceholder(parent);
		_parent = parent;
		_kind = TreeListEditKind.Create;
		_isContainer = isContainer;
		_original = string.Empty;
		_text = string.Empty;
		_selectionMode = NameSelectionMode.Stem;
		_issue = null;

		return true;
	}

	internal void SetText(string text)
	{
		if (_node is null)
			return;

		_text = text;
		_issue = text == _original && _kind == TreeListEditKind.Rename ? null : _policy.Validate(CreateRequest(text));
	}

	internal void CycleSelection() => _selectionMode = NameSelectionOperations.Next(_selectionMode);

	/// <summary>
	/// Commits the typed name; the edit ends when the name is applied or dropped, and stays open with its issue
	/// when the host refuses or fails it.
	/// </summary>
	/// <returns>How the commit ended, and the host's answer when it was asked.</returns>
	internal async Task<(TreeListEditOutcome Outcome, TreeListEditResult? Result)> CommitAsync(string text, CancellationToken cancellationToken)
	{
		if (_node is null || _isCommitting)
			return (TreeListEditOutcome.Ignored, null);

		_text = text;

		if ((_kind == TreeListEditKind.Rename && text == _original) || (_kind == TreeListEditKind.Create && string.IsNullOrWhiteSpace(text)))
		{
			Cancel();
			return (TreeListEditOutcome.Unchanged, null);
		}

		_issue = _policy.Validate(CreateRequest(text));

		if (_issue is { Severity: TreeListEditSeverity.Error })
			return (TreeListEditOutcome.Rejected, TreeListEditResult.Rejected(_issue));

		_isCommitting = true;
		TreeListEditResult result;

		try
		{
			result = await _policy.CommitAsync(CreateRequest(text), cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			_isCommitting = false;
			return (TreeListEditOutcome.Canceled, null);
		}
		catch (Exception exception)
		{
			_isCommitting = false;
			_issue = new TreeListEditIssue(TreeListEditSeverity.Error, exception.Message);

			return (TreeListEditOutcome.Failed, TreeListEditResult.Failed(_issue));
		}

		_isCommitting = false;

		if (result.Outcome == TreeListEditOutcome.Committed)
			Cancel();
		else
			_issue = result.Issue;

		return (result.Outcome, result);
	}

	/// <summary>
	/// Ends the edit when its row left the tree or lies below a collapsed node, because nothing shows its box any more.
	/// </summary>
	internal void CancelIfRowGone()
	{
		if (_node is not null && (_node.IsDetached || _getIndex(_node) < 0))
			Cancel();
	}

	/// <summary>Ends the edit and removes the placeholder row of a new item.</summary>
	internal void Cancel()
	{
		if (_node is null)
			return;

		RowNode<TItem, TKey> node = _node;

		_node = null;
		_parent = null;
		_issue = null;
		_isCommitting = false;

		if (node.Kind == TreeListRowKind.Placeholder)
			_nodes.RemovePlaceholder(node);
	}

	private TreeListEditRequest<TItem, TKey> CreateRequest(string text)
	{
		RowNode<TItem, TKey>? target = _kind == TreeListEditKind.Rename ? _node : _parent;

		if (target is null || (target.IsRoot && _kind == TreeListEditKind.Create))
			return new TreeListEditRequest<TItem, TKey>(_kind, text) { IsContainer = _isContainer };

		return new TreeListEditRequest<TItem, TKey>(_kind, text)
		{
			HasItem = true,
			Item = target.Item,
			Key = target.Key,
			IsContainer = _isContainer,
		};
	}
}

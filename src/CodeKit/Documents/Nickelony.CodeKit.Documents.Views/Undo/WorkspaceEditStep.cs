namespace Nickelony.CodeKit.Documents.Views.Undo;

// The changes that one undo takes back, in the order they were made.
internal sealed class WorkspaceEditStep(string title)
{
	private readonly List<WorkspaceEditAction> _actions = [];

	internal string Title { get; } = title;

	internal IReadOnlyList<WorkspaceEditAction> Actions => _actions;

	internal void Add(WorkspaceEditAction action)
	{
		lock (_actions)
			_actions.Add(action);
	}

	internal IReadOnlyList<WorkspaceEditAction> Capture()
	{
		lock (_actions)
			return [.. _actions];
	}
}

namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>An edit policy whose answers a test scripts, and which records the requests it commits.</summary>
internal sealed class ScriptedEditPolicy : ITreeListEditPolicy<FakeNode, string>
{
	public Func<FakeNode, bool> CanRenameItem { get; set; } = _ => true;

	public Func<TreeListEditRequest<FakeNode, string>, TreeListEditIssue?> ValidateRequest { get; set; } = _ => null;

	public Func<TreeListEditRequest<FakeNode, string>, TreeListEditResult> CommitRequest { get; set; } =
		request => TreeListEditResult.Committed(request.Text);

	public List<TreeListEditRequest<FakeNode, string>> Commits { get; } = [];

	public bool CanRename(FakeNode item) => CanRenameItem(item);

	public TreeListEditIssue? Validate(TreeListEditRequest<FakeNode, string> request) => ValidateRequest(request);

	/// <summary>The work of a commit that ends when the task it returns does, or <see langword="null"/> to answer at once.</summary>
	public Func<TreeListEditRequest<FakeNode, string>, CancellationToken, Task<TreeListEditResult>>? CommitWork { get; set; }

	public Task<TreeListEditResult> CommitAsync(TreeListEditRequest<FakeNode, string> request, CancellationToken cancellationToken)
	{
		Commits.Add(request);
		return CommitWork is { } work ? work(request, cancellationToken) : Task.FromResult(CommitRequest(request));
	}
}

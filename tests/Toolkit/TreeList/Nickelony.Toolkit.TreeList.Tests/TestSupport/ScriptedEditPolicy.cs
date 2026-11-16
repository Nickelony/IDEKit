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

	public Task<TreeListEditResult> CommitAsync(TreeListEditRequest<FakeNode, string> request, CancellationToken cancellationToken)
	{
		Commits.Add(request);
		return Task.FromResult(CommitRequest(request));
	}
}

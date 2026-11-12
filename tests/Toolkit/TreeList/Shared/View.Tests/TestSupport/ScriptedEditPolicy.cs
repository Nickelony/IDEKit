#if AVALONIATREELIST
using Avalonia;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST
/// <summary>An edit policy that accepts every name and records the texts it validated and committed.</summary>
internal sealed class ScriptedEditPolicy : ITreeListEditPolicy<FakeViewNode, string>
{
	public List<string> Validated { get; } = [];

	public List<string> Committed { get; } = [];

	/// <summary>The issue that every validation reports, or <see langword="null"/> for none.</summary>
	public TreeListEditIssue? Issue { get; set; }

	public bool CanRename(FakeViewNode item) => true;

	public TreeListEditIssue? Validate(TreeListEditRequest<FakeViewNode, string> request)
	{
		Validated.Add(request.Text);
		return Issue;
	}

	public Task<TreeListEditResult> CommitAsync(TreeListEditRequest<FakeViewNode, string> request, CancellationToken cancellationToken)
	{
		Committed.Add(request.Text);
		return Task.FromResult(TreeListEditResult.CommittedWithoutKey());
	}
}

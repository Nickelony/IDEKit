#if AVALONIATREELIST
using Avalonia;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST
/// <summary>An edit policy that accepts every name.</summary>
internal sealed class ScriptedEditPolicy : ITreeListEditPolicy<FakeViewNode, string>
{
	public bool CanRename(FakeViewNode item) => true;

	public TreeListEditIssue? Validate(TreeListEditRequest<FakeViewNode, string> request) => null;

	public Task<TreeListEditResult> CommitAsync(TreeListEditRequest<FakeViewNode, string> request, CancellationToken cancellationToken) =>
		Task.FromResult(TreeListEditResult.CommittedWithoutKey());
}

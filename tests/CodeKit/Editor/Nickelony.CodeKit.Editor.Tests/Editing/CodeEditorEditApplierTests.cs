using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Testing;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class CodeEditorEditApplierTests
{
	[TestMethod]
	public void ApplyPlan_OfOverlappingEdits_ReportsNoEditAndNeverReachesTheEditTarget()
	{
		// The fake editor's edit target throws, so a batch that reached it would fail the test.
		var editor = new FakeCodeEditor(5);

		bool applied = CodeEditorEditApplier.ApplyPlan(
			editor,
			_ => [new TextIncrementalEdit(new TextRange(0, 3), "a"), new TextIncrementalEdit(new TextRange(2, 2), "b")],
			editTarget: null
		);

		Assert.IsFalse(applied);
	}

	[TestMethod]
	public void ApplyPlan_OfAPlanWithNoEdit_ReportsNoEdit()
	{
		var editor = new FakeCodeEditor(5);
		Assert.IsFalse(CodeEditorEditApplier.ApplyPlan(editor, _ => [], editTarget: null));
	}
}

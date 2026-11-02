namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class LenientTextEditPreparationTests
{
	[TestMethod]
	public void Create_WithoutSkippedIssues_HasNoSkippedEntries()
	{
		var result = LenientTextEditPreparation.Create(new PreparedTextEdits([]), []);

		Assert.IsFalse(result.HasSkippedEntries);
		Assert.IsEmpty(result.SkippedIssues);
	}

	[TestMethod]
	public void Create_CopiesTheSkippedIssues()
	{
		var issues = new List<TextEditPreparationIssue>
		{
			new(kind: TextEditPreparationIssueKind.RangeOutOfBounds, editIndex: 0, relatedEditIndex: null, message: "outside"),
		};

		var result = LenientTextEditPreparation.Create(new PreparedTextEdits([]), issues);
		issues.Clear();

		Assert.IsTrue(result.HasSkippedEntries);
		Assert.HasCount(1, result.SkippedIssues);
	}

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => LenientTextEditPreparation.Create(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => LenientTextEditPreparation.Create(new PreparedTextEdits([]), null!));
	}
}

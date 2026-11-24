namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies where <see cref="LineCommentPlacementMode.AtMinimumIndentation"/> puts the delimiter,
/// and that it round-trips.
/// </summary>
[TestClass]
public sealed class LineCommentPlacementTests
{
	private static readonly CommentSyntax s_syntax = new("//", null, StringLiteralStyles.None);

	private static string Toggle(string text, LineCommentPlacementMode placement)
	{
		var snapshot = new StringTextSnapshot(text);

		var request = new LineCommentRequest(
			snapshot,
			Selection: new TextRange(0, text.Length),
			Syntax: s_syntax,
			Action: LineCommentActionKind.Toggle,
			Spacing: LineCommentSpacingStyle.SpaceAfterDelimiter
		)
		{
			Placement = placement,
		};

		return LineCommentPlanner.TryCreateEdit(request, out LineCommentEdit edit)
			? text.Remove(edit.ReplaceRange.Offset, edit.ReplaceRange.Length).Insert(edit.ReplaceRange.Offset, edit.NewText)
			: text;
	}

	[TestMethod]
	public void AtMinimumIndentation_AlignsTheDelimitersAtTheSharedIndentation() =>
		Assert.AreEqual("  //   a\n  // b\n  //     c", Toggle("    a\n  b\n      c", LineCommentPlacementMode.AtMinimumIndentation));

	[TestMethod]
	public void AtLineIndentation_PutsEachDelimiterAfterItsOwnIndentation() =>
		Assert.AreEqual("    // a\n  // b\n      // c", Toggle("    a\n  b\n      c", LineCommentPlacementMode.AtLineIndentation));

	[TestMethod]
	public void AtMinimumIndentation_SkipsABlankLineAmongTextLines() =>
		Assert.AreEqual("  // a\n\n  // b", Toggle("  a\n\n  b", LineCommentPlacementMode.AtMinimumIndentation));

	[TestMethod]
	public void AtMinimumIndentation_ForcesTheDelimiterOntoEveryLineWhenAllAreBlank() =>
		Assert.AreEqual("// \n// \n", Toggle("\n\n", LineCommentPlacementMode.AtMinimumIndentation));

	[TestMethod]
	public void AtLineIndentation_LeavesAllBlankLinesAlone() => Assert.AreEqual("\n", Toggle("\n", LineCommentPlacementMode.AtLineIndentation));

	[TestMethod]
	public void AtMinimumIndentation_ASharedTabIndentation_KeepsTheTabBeforeTheDelimiter() =>
		Assert.AreEqual("\t// a\n\t// \tb", Toggle("\ta\n\t\tb", LineCommentPlacementMode.AtMinimumIndentation));

	[TestMethod]
	public void AtMinimumIndentation_TabsAndSpacesShareNoIndentation() =>
		Assert.AreEqual("// \ta\n//   b", Toggle("\ta\n  b", LineCommentPlacementMode.AtMinimumIndentation));

	[TestMethod]
	public void AtMinimumIndentation_ToggleTwice_RestoresTheText()
	{
		const string text = "    a\n  b\n\n      c";

		string commented = Toggle(text, LineCommentPlacementMode.AtMinimumIndentation);

		Assert.AreEqual(text, Toggle(commented, LineCommentPlacementMode.AtMinimumIndentation));
	}

	[TestMethod]
	public void AtMinimumIndentation_ASelectionOfThirtyThousandBlankLines_CommentsEachOfThem()
	{
		string text = new('\n', 30_000);

		Assert.AreEqual(string.Concat(Enumerable.Repeat("// \n", 30_000)), Toggle(text, LineCommentPlacementMode.AtMinimumIndentation));
	}

	[TestMethod]
	[TestCategory("Performance")]
	public void AtMinimumIndentation_ASelectionOfThirtyThousandBlankLines_StaysLinear()
	{
		string text = new('\n', 30_000);

		var watch = System.Diagnostics.Stopwatch.StartNew();
		_ = Toggle(text, LineCommentPlacementMode.AtMinimumIndentation);
		watch.Stop();

		Assert.IsLessThan(1_000L, watch.ElapsedMilliseconds, "The toggle took " + watch.ElapsedMilliseconds + " ms.");
	}

	[TestMethod]
	public void TheRequest_DefaultsToThePlacementAtTheIndentationOfEachLine() =>
		Assert.AreEqual(LineCommentPlacementMode.AtLineIndentation, default(LineCommentRequest).Placement);
}

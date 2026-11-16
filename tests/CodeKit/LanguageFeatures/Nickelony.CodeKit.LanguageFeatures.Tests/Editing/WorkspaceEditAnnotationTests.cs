using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

/// <summary>
/// Pins the change annotations that the changes of a <see cref="WorkspaceEdit"/> carry and the groups the edit makes
/// of them.
/// </summary>
[TestClass]
public sealed class WorkspaceEditAnnotationTests
{
	private static readonly ChangeAnnotation s_comments = new("Changes in comments")
	{
		Description = "Touches text that is not code.",
		NeedsConfirmation = true,
	};

	private static readonly ChangeAnnotation s_tests = new("Changes in tests");

	private static TextEdit Edit(ChangeAnnotation? annotation = null) =>
		new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "x") { Annotation = annotation };

	[TestMethod]
	public void ChangeAnnotation_KeepsItsMembers_AndRejectsABlankLabel()
	{
		Assert.AreEqual("Changes in comments", s_comments.Label);
		Assert.AreEqual("Touches text that is not code.", s_comments.Description);
		Assert.IsTrue(s_comments.NeedsConfirmation);
		Assert.IsNull(s_tests.Description);
		Assert.IsFalse(s_tests.NeedsConfirmation);

		Assert.ThrowsExactly<ArgumentNullException>(() => new ChangeAnnotation(null!));
		Assert.ThrowsExactly<ArgumentException>(() => new ChangeAnnotation("  "));
	}

	[TestMethod]
	public void ATextEdit_ComparesItsAnnotationWithTheRestOfItsMembers()
	{
		Assert.AreEqual(
			Edit(s_comments),
			Edit(new ChangeAnnotation("Changes in comments") { Description = "Touches text that is not code.", NeedsConfirmation = true })
		);

		Assert.AreNotEqual(Edit(s_comments), Edit(s_tests));
		Assert.AreNotEqual(Edit(s_comments), Edit());
	}

	[TestMethod]
	public void AFileOperation_ComparesItsAnnotationWithTheRestOfItsMembers()
	{
		DocumentUri target = TestDocumentUris.Of("a.lua");

		Assert.AreEqual(new CreateFile(target) { Annotation = s_comments }, new CreateFile(target) { Annotation = s_comments });
		Assert.AreNotEqual(new CreateFile(target) { Annotation = s_comments }, new CreateFile(target));
		Assert.AreNotEqual(new DeleteFile(target) { Annotation = s_comments }, new DeleteFile(target) { Annotation = s_tests });

		Assert.AreNotEqual(
			new RenameFile(target, TestDocumentUris.Of("b.lua")) { Annotation = s_comments },
			new RenameFile(target, TestDocumentUris.Of("b.lua"))
		);

		Assert.AreEqual(
			new RenameFile(target, TestDocumentUris.Of("b.lua")) { Annotation = s_comments }.GetHashCode(),
			new RenameFile(target, TestDocumentUris.Of("b.lua")) { Annotation = s_comments }.GetHashCode()
		);
	}

	[TestMethod]
	public void AnEditWithoutAnnotations_HasNoGroupAndNeedsNoConfirmation()
	{
		var edit = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [Edit()])]);

		Assert.IsEmpty(edit.AnnotationGroups);
		Assert.IsFalse(edit.NeedsConfirmation);
	}

	[TestMethod]
	public void AnAnnotationThatNeedsNoConfirmation_FormsAGroupAndLeavesTheEditUnconfirmed()
	{
		var edit = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [Edit(s_tests)])]);

		ChangeAnnotationGroup group = Assert.ContainsSingle(edit.AnnotationGroups);

		Assert.AreEqual("Changes in tests", group.Label);
		Assert.IsFalse(group.NeedsConfirmation);
		Assert.IsFalse(edit.NeedsConfirmation);
	}

	[TestMethod]
	public void TheGroups_FollowTheOrderOfTheFirstChangeOfEachLabel_AndNameEachDocumentOnce()
	{
		DocumentUri first = TestDocumentUris.Of("first.lua");
		DocumentUri second = TestDocumentUris.Of("second.lua");

		var edit = new WorkspaceEdit([
			new TextDocumentEdit(first, [Edit(s_tests), Edit(s_comments), Edit(s_comments)]),
			new TextDocumentEdit(second, [Edit(s_comments)]),
			new TextDocumentEdit(first, [Edit(s_tests)]),
		]);

		Assert.AreSequenceEqual(["Changes in tests", "Changes in comments"], [.. edit.AnnotationGroups.Select(group => group.Label)]);
		Assert.AreSequenceEqual([first], edit.AnnotationGroups[0].DocumentUris);
		Assert.AreSequenceEqual([first, second], edit.AnnotationGroups[1].DocumentUris);
		Assert.IsTrue(edit.NeedsConfirmation);
	}

	[TestMethod]
	public void AGroup_CollectsTheDistinctDescriptions_AndAsksForConfirmationWhenAnyAnnotationDoes()
	{
		var plain = new ChangeAnnotation("Same label");
		var described = new ChangeAnnotation("Same label") { Description = "Because" };
		var confirmed = new ChangeAnnotation("Same label") { Description = "Because", NeedsConfirmation = true };

		var edit = new WorkspaceEdit([new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [Edit(plain), Edit(described), Edit(confirmed)])]);

		ChangeAnnotationGroup group = Assert.ContainsSingle(edit.AnnotationGroups);

		Assert.AreSequenceEqual(["Because"], group.Descriptions);
		Assert.IsTrue(group.NeedsConfirmation);
	}

	[TestMethod]
	public void TheGroups_CountEveryFileOfAnAnnotatedFileOperation()
	{
		DocumentUri created = TestDocumentUris.Of("created.lua");
		DocumentUri old = TestDocumentUris.Of("old.lua");
		DocumentUri moved = TestDocumentUris.Of("moved.lua");
		DocumentUri doomed = TestDocumentUris.Of("doomed.lua");

		var edit = new WorkspaceEdit([
			new CreateFile(created) { Annotation = s_tests },
			new RenameFile(old, moved) { Annotation = s_tests },
			new DeleteFile(doomed) { Annotation = s_tests },
		]);

		ChangeAnnotationGroup group = Assert.ContainsSingle(edit.AnnotationGroups);

		Assert.AreSequenceEqual([created, old, moved, doomed], group.DocumentUris);
	}

	[TestMethod]
	public void TwoEditsOfTheSameChanges_AreEqual_AndAnotherAnnotationMakesThemDiffer()
	{
		DocumentUri target = TestDocumentUris.Of("a.lua");

		Assert.AreEqual(
			new WorkspaceEdit([new TextDocumentEdit(target, [Edit(s_comments)])]),
			new WorkspaceEdit([new TextDocumentEdit(target, [Edit(s_comments)])])
		);

		Assert.AreNotEqual(
			new WorkspaceEdit([new TextDocumentEdit(target, [Edit(s_comments)])]),
			new WorkspaceEdit([new TextDocumentEdit(target, [Edit(s_tests)])])
		);
	}
}

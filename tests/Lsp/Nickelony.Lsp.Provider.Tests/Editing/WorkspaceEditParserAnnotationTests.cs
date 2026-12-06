using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how <see cref="WorkspaceEditParser"/> keeps the change annotations that a server attaches to the changes
/// of an edit.
/// </summary>
[TestClass]
public sealed class WorkspaceEditParserAnnotationTests
{
	private static readonly IReadOnlyDictionary<string, WorkspaceEditChangeAnnotationPayload> s_annotations = new Dictionary<
		string,
		WorkspaceEditChangeAnnotationPayload
	>
	{
		["comments"] = new("Changes in comments", NeedsConfirmation: true, Description: "Touches text that is not code."),
		["tests"] = new("Changes in tests", NeedsConfirmation: false, Description: null),
		["unlabeled"] = new(Label: null, NeedsConfirmation: true, Description: null),
	};

	private static string UriOf(string fileName) => FileUriConversion.FromPath(Path.Combine(Path.GetTempPath(), fileName));

	private static TextEditPayload Edit(string newText, string? annotationId) =>
		new(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), newText, annotationId);

	private static WorkspaceDocumentChangePayload TextChange(string uri, params TextEditPayload[] edits) =>
		new(textDocument: new OptionalVersionedTextDocumentIdentifier(uri, Version: null), edits, kind: null, uri: null, oldUri: null, newUri: null);

	private static WorkspaceDocumentChangePayload Operation(
		string kind,
		string? uri = null,
		string? oldUri = null,
		string? newUri = null,
		string? annotationId = null
	)
	{
		return new(textDocument: null, edits: null, kind, uri, oldUri, newUri, options: null, annotationId);
	}

	private static WorkspaceEdit? Parse(WorkspaceEditPayload response, bool allowsResourceOperations = false) =>
		WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, allowsResourceOperations: allowsResourceOperations);

	[TestMethod]
	public void Parse_ResolvesTheAnnotationIdOfATextEditAgainstTheDeclaredAnnotations()
	{
		var response = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [TextChange(UriOf("a.cs"), Edit("x", "comments"), Edit("y", annotationId: null))],
			changeAnnotations: s_annotations
		);

		WorkspaceEdit edit = Parse(response)!;
		IReadOnlyList<TextEdit> edits = Assert.ContainsSingle(edit.DocumentEdits).TextEdits;

		Assert.AreEqual(
			new ChangeAnnotation("Changes in comments") { Description = "Touches text that is not code.", NeedsConfirmation = true },
			edits[0].Annotation
		);

		Assert.IsNull(edits[1].Annotation);
		Assert.IsTrue(edit.NeedsConfirmation);
	}

	[TestMethod]
	public void Parse_TakesTheIdentifierAsTheLabelOfAnAnnotationThatHasNone()
	{
		var response = new WorkspaceEditPayload(null, [TextChange(UriOf("a.cs"), Edit("x", "unlabeled"))], s_annotations);

		TextEdit edit = Assert.ContainsSingle(Assert.ContainsSingle(Parse(response)!.DocumentEdits).TextEdits);

		Assert.AreEqual("unlabeled", edit.Annotation?.Label);
		Assert.IsTrue(edit.Annotation?.NeedsConfirmation);
	}

	[TestMethod]
	public void Parse_ReadsAnAnnotationWhoseNeedsConfirmationTheServerOmitted_AsNeedingNone()
	{
		var annotations = new Dictionary<string, WorkspaceEditChangeAnnotationPayload>
		{
			["omitted"] = new("Changes in tests", NeedsConfirmation: null, Description: null),
		};

		var response = new WorkspaceEditPayload(null, [TextChange(UriOf("a.cs"), Edit("x", "omitted"))], annotations);

		WorkspaceEdit edit = Parse(response)!;

		Assert.IsFalse(Assert.ContainsSingle(Assert.ContainsSingle(edit.DocumentEdits).TextEdits).Annotation!.NeedsConfirmation);
		Assert.IsFalse(edit.NeedsConfirmation);
	}

	[TestMethod]
	public void Parse_AppliesAnEditWhoseAnnotationIdTheServerNeverDeclared_AsAnUnannotatedOne()
	{
		var response = new WorkspaceEditPayload(null, [TextChange(UriOf("a.cs"), Edit("x", "missing"))], s_annotations);

		WorkspaceEdit edit = Parse(response)!;

		Assert.IsNull(Assert.ContainsSingle(Assert.ContainsSingle(edit.DocumentEdits).TextEdits).Annotation);
		Assert.IsFalse(edit.NeedsConfirmation);
		Assert.IsEmpty(edit.AnnotationGroups);
	}

	[TestMethod]
	public void Parse_WithoutDeclaredAnnotations_LeavesEveryEditUnannotated()
	{
		var response = new WorkspaceEditPayload(null, [TextChange(UriOf("a.cs"), Edit("x", "comments"))]);
		Assert.IsNull(Assert.ContainsSingle(Assert.ContainsSingle(Parse(response)!.DocumentEdits).TextEdits).Annotation);
	}

	[TestMethod]
	public void Parse_KeepsTheAnnotationsOfAnOrderedEditOnItsTextEditsAndFileOperations()
	{
		string created = UriOf("created.cs");
		string old = UriOf("old.cs");
		string moved = UriOf("moved.cs");
		string doomed = UriOf("doomed.cs");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				Operation("create", uri: created, annotationId: "tests"),
				TextChange(UriOf("a.cs"), Edit("x", "comments")),
				Operation(kind: "rename", oldUri: old, newUri: moved, annotationId: "comments"),
				Operation("delete", uri: doomed),
			],

			changeAnnotations: s_annotations
		);

		WorkspaceEdit edit = Parse(response, allowsResourceOperations: true)!;

		Assert.AreEqual("Changes in tests", ((CreateFile)edit.Changes[0]).Annotation?.Label);
		Assert.AreEqual("Changes in comments", Assert.ContainsSingle(((TextDocumentEdit)edit.Changes[1]).TextEdits).Annotation?.Label);
		Assert.AreEqual("Changes in comments", ((RenameFile)edit.Changes[2]).Annotation?.Label);
		Assert.IsNull(((DeleteFile)edit.Changes[3]).Annotation);

		Assert.AreSequenceEqual(["Changes in tests", "Changes in comments"], [.. edit.AnnotationGroups.Select(group => group.Label)]);
	}

	[TestMethod]
	public void Parse_GroupsTheAnnotatedChangesByLabelWithTheFilesTheyTouch()
	{
		string first = UriOf("first.cs");
		string second = UriOf("second.cs");
		string old = UriOf("old.cs");
		string moved = UriOf("moved.cs");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				TextChange(first, Edit("a", "comments"), Edit("b", "comments")),
				TextChange(second, Edit("c", "tests")),
				Operation(kind: "rename", oldUri: old, newUri: moved, annotationId: "comments"),
			],

			changeAnnotations: s_annotations
		);

		WorkspaceEdit edit = Parse(response, allowsResourceOperations: true)!;

		ChangeAnnotationGroup comments = edit.AnnotationGroups[0];

		Assert.AreEqual("Changes in comments", comments.Label);
		Assert.IsTrue(comments.NeedsConfirmation);
		Assert.AreSequenceEqual(["Touches text that is not code."], comments.Descriptions);
		Assert.AreEqual(3, comments.DocumentUris.Count);
		Assert.AreEqual("Changes in tests", edit.AnnotationGroups[1].Label);
		Assert.IsFalse(edit.AnnotationGroups[1].NeedsConfirmation);
	}

	[TestMethod]
	public void Parse_OfTheSameResponseTwice_GivesEqualEditsAndNotEqualOnesWhenAnAnnotationDiffers()
	{
		var response = new WorkspaceEditPayload(null, [TextChange(UriOf("a.cs"), Edit("x", "comments"))], s_annotations);
		var other = new WorkspaceEditPayload(null, [TextChange(UriOf("a.cs"), Edit("x", "tests"))], s_annotations);

		Assert.AreEqual(Parse(response), Parse(response));
		Assert.AreNotEqual(Parse(response), Parse(other));
	}
}

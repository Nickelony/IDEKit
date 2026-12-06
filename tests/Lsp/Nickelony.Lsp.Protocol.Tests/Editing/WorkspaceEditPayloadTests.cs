using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class WorkspaceEditPayloadTests
{
	[TestMethod]
	public void Constructor_DefensivelyClonesNestedEditCollections()
	{
		IReadOnlyList<TextEditPayload> edits = [new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x")];

		var changes = new Dictionary<string, IReadOnlyList<TextEditPayload>?> { [new Uri(TestPaths.Script("first.ext")).AbsoluteUri] = edits };

		WorkspaceDocumentChangePayload[] documentChanges =
		[
			new WorkspaceDocumentChangePayload(
				textDocument: new OptionalVersionedTextDocumentIdentifier(new Uri(TestPaths.Script("first.ext")).AbsoluteUri, Version: null),
				edits,
				kind: null,
				uri: null,
				oldUri: null,
				newUri: null
			),
		];

		var response = new WorkspaceEditPayload(changes, documentChanges);

		changes.Clear();

		documentChanges[0] = new WorkspaceDocumentChangePayload(
			textDocument: new OptionalVersionedTextDocumentIdentifier(new Uri(TestPaths.Script("second.ext")).AbsoluteUri, Version: null),
			edits,
			kind: "rename",
			uri: null,
			oldUri: new Uri(TestPaths.Script("first.ext")).AbsoluteUri,
			newUri: new Uri(TestPaths.Script("second.ext")).AbsoluteUri
		);

		Assert.IsNotNull(response.Changes);
		Assert.HasCount(1, response.Changes);
		Assert.IsNotNull(response.DocumentChanges);
		Assert.HasCount(1, response.DocumentChanges);
		Assert.AreEqual(new Uri(TestPaths.Script("first.ext")).AbsoluteUri, response.DocumentChanges[0].TextDocument?.Uri);
		Assert.IsFalse(response.DocumentChanges[0].IsResourceOperation);
	}

	[TestMethod]
	public void Deserialize_PreservesResourceOperationMetadataInDocumentChanges()
	{
		string firstPath = TestPaths.Script("first.ext");
		string secondPath = TestPaths.Script("second.ext");

		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(
			new
			{
				documentChanges = new object[]
				{
					new
					{
						textDocument = new { uri = new Uri(firstPath).AbsoluteUri },

						edits = new object[]
						{
							new { range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 5 } }, newText = "local" },
						},
					},

					new
					{
						kind = "rename",
						oldUri = new Uri(firstPath).AbsoluteUri,
						newUri = new Uri(secondPath).AbsoluteUri,
					},
				},
			}
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Value.DocumentChanges);
		Assert.HasCount(2, response.Value.DocumentChanges);
		Assert.AreEqual(firstPath, Path.GetFullPath(new Uri(response.Value.DocumentChanges[0].TextDocument?.Uri ?? string.Empty).LocalPath));
		Assert.AreEqual("rename", response.Value.DocumentChanges[1].Kind);
		Assert.AreEqual(new Uri(firstPath).AbsoluteUri, response.Value.DocumentChanges[1].OldUri);
		Assert.AreEqual(new Uri(secondPath).AbsoluteUri, response.Value.DocumentChanges[1].NewUri);
		Assert.IsTrue(response.Value.DocumentChanges[1].IsResourceOperation);
	}

	[TestMethod]
	[DataRow("create", WorkspaceDocumentChangePayload.CreateKind)]
	[DataRow("rename", WorkspaceDocumentChangePayload.RenameKind)]
	[DataRow("delete", WorkspaceDocumentChangePayload.DeleteKind)]
	public void KindConstants_AreTheWireValuesOfTheThreeResourceOperations(string wireKind, string expectedKind)
	{
		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(
			new { documentChanges = new object[] { new { kind = wireKind, uri = new Uri(TestPaths.Script("first.ext")).AbsoluteUri } } }
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Value.DocumentChanges);
		Assert.AreEqual(expectedKind, response.Value.DocumentChanges[0].Kind);
	}

	[TestMethod]
	[DataRow(WorkspaceDocumentChangePayload.CreateKind, true)]
	[DataRow(WorkspaceDocumentChangePayload.RenameKind, true)]
	[DataRow(WorkspaceDocumentChangePayload.DeleteKind, true)]
	[DataRow("copy", false)]
	[DataRow("Create", false)]
	[DataRow(null, false)]
	public void IsResourceOperation_IsTrueOnlyForAKindOfTheThree(string? kind, bool expected)
	{
		var change = new WorkspaceDocumentChangePayload(textDocument: null, edits: null, kind, uri: null, oldUri: null, newUri: null);

		Assert.AreEqual(expected, change.IsResourceOperation);
		Assert.AreEqual(kind, change.Kind);
	}

	[TestMethod]
	public void Deserialize_PreservesTheOptionalDocumentVersionInDocumentChanges()
	{
		string filePath = TestPaths.Script("first.ext");

		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(
			new
			{
				documentChanges = new object[]
				{
					new
					{
						textDocument = new { uri = new Uri(filePath).AbsoluteUri, version = 7 },

						edits = new object[]
						{
							new { range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 5 } }, newText = "local" },
						},
					},

					new { textDocument = new { uri = new Uri(filePath).AbsoluteUri, version = (int?)null }, edits = Array.Empty<object>() },
				},
			}
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Value.DocumentChanges);
		Assert.HasCount(2, response.Value.DocumentChanges);

		// A server-sent version round-trips so a consumer can reject edits computed against a stale document.
		Assert.AreEqual(7, response.Value.DocumentChanges[0].TextDocument?.Version);

		// A null version explicitly means "apply to the current version".
		Assert.IsNotNull(response.Value.DocumentChanges[1].TextDocument);
		Assert.IsNull(response.Value.DocumentChanges[1].TextDocument!.Value.Version);
	}

	[TestMethod]
	public void Deserialize_ClonesNestedCollectionsIntoDetachedSnapshots()
	{
		string filePath = TestPaths.Script("first.ext");

		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(
			new
			{
				changes = new Dictionary<string, object[]>
				{
					[new Uri(filePath).AbsoluteUri] =
					[
						new { range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } }, newText = "x" },
					],
				},
			}
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Value.Changes);

		IReadOnlyList<TextEditPayload>? edits = response.Value.Changes[new Uri(filePath).AbsoluteUri];

		Assert.IsNotNull(edits);
		Assert.HasCount(1, edits);
		Assert.AreEqual("x", edits[0].NewText);
	}

	[TestMethod]
	public void Deserialize_PayloadWithoutCollections_LeavesTheCollectionsNull()
	{
		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(new { });

		Assert.IsNotNull(response);
		Assert.IsNull(response.Value.Changes);
		Assert.IsNull(response.Value.DocumentChanges);
		Assert.IsNull(response.Value.ChangeAnnotations);
	}

	[TestMethod]
	public void Deserialize_ChangeAnnotations_ParsesTheMap()
	{
		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(
			new
			{
				changeAnnotations = new Dictionary<string, object>
				{
					["rename-1"] = new
					{
						label = "Rename symbol",
						needsConfirmation = true,
						description = "Applies to every reference.",
					},
				},
			}
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Value.ChangeAnnotations);
		Assert.HasCount(1, response.Value.ChangeAnnotations);

		WorkspaceEditChangeAnnotationPayload annotation = response.Value.ChangeAnnotations["rename-1"];

		Assert.AreEqual("Rename symbol", annotation.Label);
		Assert.IsTrue(annotation.NeedsConfirmation);
		Assert.AreEqual("Applies to every reference.", annotation.Description);
	}

	[TestMethod]
	public void Constructor_DefensivelyClonesChangeAnnotations()
	{
		var source = new Dictionary<string, WorkspaceEditChangeAnnotationPayload>
		{
			["rename-1"] = new("Rename symbol", NeedsConfirmation: true, Description: "Applies to every reference."),
		};

		var response = new WorkspaceEditPayload(null, null, source);

		source["delete-1"] = new("Delete file", NeedsConfirmation: null, Description: null);
		source["rename-1"] = new("Replaced", NeedsConfirmation: null, Description: null);

		Assert.IsNotNull(response.ChangeAnnotations);
		Assert.HasCount(1, response.ChangeAnnotations);
		Assert.AreEqual("Rename symbol", response.ChangeAnnotations["rename-1"].Label);
	}

	[TestMethod]
	public void Deserialize_PreservesAnnotatedEditAnnotationId()
	{
		string filePath = TestPaths.Script("first.ext");

		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(
			new
			{
				documentChanges = new object[]
				{
					new
					{
						textDocument = new { uri = new Uri(filePath).AbsoluteUri },

						edits = new object[]
						{
							new
							{
								range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 5 } },
								newText = "local",
								annotationId = "rename-1",
							},
						},
					},
				},
			}
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Value.DocumentChanges);

		TextEditPayload edit = response.Value.DocumentChanges![0].Edits![0];

		Assert.AreEqual("rename-1", edit.AnnotationId);

		string serializedEdit = JsonSerializer.Serialize(edit);

		Assert.Contains("\"annotationId\":\"rename-1\"", serializedEdit);
	}

	[TestMethod]
	public void Deserialize_PreservesResourceOperationOptions()
	{
		string firstPath = TestPaths.Script("first.ext");
		string secondPath = TestPaths.Script("second.ext");

		WorkspaceEditPayload? response = DeserializeWorkspaceEditPayload(
			new
			{
				documentChanges = new object[]
				{
					new
					{
						kind = "rename",
						oldUri = new Uri(firstPath).AbsoluteUri,
						newUri = new Uri(secondPath).AbsoluteUri,
						options = new { overwrite = true, ignoreIfExists = false },
					},

					new
					{
						kind = "delete",
						uri = new Uri(firstPath).AbsoluteUri,
						options = new { recursive = true, ignoreIfNotExists = true },
					},
				},
			}
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Value.DocumentChanges);

		WorkspaceResourceOperationOptionsPayload renameOptions = response.Value.DocumentChanges![0].Options!.Value;

		Assert.IsTrue(renameOptions.Overwrite);
		Assert.IsFalse(renameOptions.IgnoreIfExists);
		Assert.IsNull(renameOptions.Recursive);

		WorkspaceResourceOperationOptionsPayload deleteOptions = response.Value.DocumentChanges[1].Options!.Value;

		Assert.IsTrue(deleteOptions.Recursive);
		Assert.IsTrue(deleteOptions.IgnoreIfNotExists);

		// The options must round-trip through serialization instead of being dropped.
		string serialized = JsonSerializer.Serialize(response.Value.DocumentChanges[1]);

		Assert.Contains("\"recursive\":true", serialized);
		Assert.Contains("\"ignoreIfNotExists\":true", serialized);
	}

	[TestMethod]
	public void Serialize_ResourceOperationChange_OmitsDocumentMembersAndComputedState()
	{
		string serialized = JsonSerializer.Serialize(
			new WorkspaceDocumentChangePayload(
				textDocument: null,
				edits: null,
				kind: "create",
				uri: "file:///C:/Workspace/created.ext",
				oldUri: null,
				newUri: null
			)
		);

		Assert.IsFalse(serialized.Contains("IsResourceOperation", StringComparison.Ordinal), serialized);
		Assert.IsFalse(serialized.Contains("isResourceOperation", StringComparison.Ordinal), serialized);

		// The protocol does not allow null values for the document members, so a resource operation
		// must omit them entirely instead of writing JSON null.
		Assert.IsFalse(serialized.Contains("\"textDocument\"", StringComparison.Ordinal), serialized);
		Assert.IsFalse(serialized.Contains("\"edits\"", StringComparison.Ordinal), serialized);
	}

	private static WorkspaceEditPayload? DeserializeWorkspaceEditPayload(object payload) =>
		JsonSerializer.Deserialize<WorkspaceEditPayload>(JsonSerializer.SerializeToElement(payload));
}

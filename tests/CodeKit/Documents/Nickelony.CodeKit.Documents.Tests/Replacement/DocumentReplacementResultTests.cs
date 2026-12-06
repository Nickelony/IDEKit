using System.Globalization;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentReplacementResultTests
{
	private static readonly string s_root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "DocumentReplacementResultTests"));

	// A named document is a file below a fixed folder, so the identity policy of the options under test applies to it.
	private static DocumentUri Document(string name) => TestDocumentUris.Of(Path.Combine(s_root, name));

	private static DocumentReplacementResult CreateResult(
		IReadOnlyList<string> changedDocumentIds,
		IReadOnlyList<string> unknownDocumentNames,
		DocumentStoreOptions? options = null
	)
	{
		return unknownDocumentNames.Count == 0
			? DocumentReplacementResult.Applied(targetResults: [], CreateChanges(changedDocumentIds), options)
			: DocumentReplacementResult.PartiallyApplied(
				targetResults: [],
				changes: CreateChanges(changedDocumentIds),
				unknownDocumentUris: [.. unknownDocumentNames.Select(Document)],
				failure: new DocumentOperationFailure(DocumentReplacementFailureCodes.TargetNotChanged, "The target did not change."),
				options
			);
	}

	// The changed target ids are derived from the changes, so a requested id list is expressed
	// as changes carrying one change per id.
	private static IReadOnlyList<DocumentReplacementChange> CreateChanges(IReadOnlyList<string> changedDocumentIds)
	{
		return ([
			.. changedDocumentIds.Select(documentId => new DocumentReplacementChange
			{
				DocumentUri = Document(documentId),
				BeforeContent = "before",
				AfterContent = "after",
				BeforeFileFormat = TestSnapshots.FileFormat,
				AfterFileFormat = TestSnapshots.FileFormat,
			}),
		]);
	}

	[TestMethod]
	public void ChangedDocumentIds_DeduplicateWithSuppliedComparerPreservingFirstOccurrence()
	{
		DocumentReplacementResult result = CreateResult(
			["Doc.lua", "doc.lua", "other.lua"],
			[],
			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } }
		);

		Assert.AreSequenceEqual([Document("Doc.lua"), Document("other.lua")], [.. result.ChangedDocumentUris]);
	}

	[TestMethod]
	public void ChangedDocumentIds_DefaultComparisonFollowsTheOperatingSystem()
	{
		DocumentReplacementResult result = CreateResult(["Doc.lua", "doc.lua"], []);

		// The default is the current platform's usual file-system semantics: case-insensitive on
		// Windows and macOS, ordinal elsewhere.
		DocumentUri[] expected =
			OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? [Document("Doc.lua")] : [Document("Doc.lua"), Document("doc.lua")];

		Assert.AreSequenceEqual(expected, [.. result.ChangedDocumentUris]);
	}

	[TestMethod]
	public void ChangedDocumentIds_CaseSensitivePolicyKeepsCaseVariantsDistinct()
	{
		DocumentReplacementResult result = CreateResult(
			["Doc.lua", "doc.lua"],
			[],
			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive } }
		);

		Assert.AreSequenceEqual([Document("Doc.lua"), Document("doc.lua")], [.. result.ChangedDocumentUris]);
	}

	[TestMethod]
	[DoNotParallelize]
	public void ChangedDocumentIds_DeduplicateOrdinallyNotCultureSensitively()
	{
		CultureInfo originalCulture = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

			DocumentReplacementResult result = CreateResult(
				["I.lua", "\u0131.lua"],
				[],
				new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } }
			);

			// Ordinal comparison keeps 'I' and 'ı' distinct, unlike Turkish-culture casing rules.
			Assert.AreSequenceEqual([Document("I.lua"), Document("\u0131.lua")], [.. result.ChangedDocumentUris]);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}

	[TestMethod]
	public void UnknownDocumentIds_DeduplicateWithSuppliedComparerPreservingFirstOccurrence()
	{
		DocumentReplacementResult result = CreateResult(
			[],
			["Doc.lua", "DOC.LUA"],
			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } }
		);

		Assert.AreSequenceEqual([Document("Doc.lua")], [.. result.UnknownDocumentUris]);
	}

	[TestMethod]
	public void ValidationFailedResult_CarriesPreparationIssues()
	{
		// The host edit-preparation layer produces ValidationFailed together with issues; the
		// library's DocumentReplacementApplier never produces ValidationFailed.
		var issue = new TextEditPreparationIssue(
			kind: TextEditPreparationIssueKind.RangeOutOfBounds,
			editIndex: 0,
			relatedEditIndex: null,
			message: "The edit range is outside the snapshot."
		);

		var result = DocumentReplacementResult.ValidationFailed(
			[issue],
			failure: new DocumentOperationFailure("PreparationFailed", "Preparation failed.")
		);

		Assert.AreEqual(DocumentReplacementOutcome.ValidationFailed, result.Outcome);
		Assert.HasCount(1, result.Issues);
		Assert.AreEqual(TextEditPreparationIssueKind.RangeOutOfBounds, result.Issues[0].Kind);
		Assert.AreEqual("The edit range is outside the snapshot.", result.Issues[0].Message);
		Assert.AreEqual("PreparationFailed", result.Failure!.Code);
	}

	[TestMethod]
	public void ValidationFailedFactory_WithoutFailure_ExposesTheEmptyMatrix()
	{
		var diagnostic = new TextEditPreparationIssue(
			kind: TextEditPreparationIssueKind.RangeOutOfBounds,
			editIndex: 0,
			relatedEditIndex: null,
			message: "The edit range is outside the snapshot."
		);

		var result = DocumentReplacementResult.ValidationFailed([diagnostic]);

		Assert.AreEqual(DocumentReplacementOutcome.ValidationFailed, result.Outcome);
		Assert.AreEqual(0, result.PreparedOperationCount);
		Assert.IsEmpty(result.TargetResults);
		Assert.IsEmpty(result.ChangedDocumentUris);
		Assert.IsEmpty(result.UnknownDocumentUris);
		Assert.HasCount(1, result.Issues);
		Assert.IsNull(result.Failure);
		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	public void AppliedFactory_ExposesTheAppliedMatrix()
	{
		var first = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("first.lua"),
			ExpectedVersion = 4,
			ObservedVersion = 5,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.Applied,
		};

		var second = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("second.lua"),
			ExpectedVersion = 4,
			ObservedVersion = 6,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.Applied,
		};

		IReadOnlyList<DocumentReplacementChange> changes = CreateChanges(["first.lua", "second.lua"]);

		var result = DocumentReplacementResult.Applied(targetResults: [first, second], changes);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);

		// The total is derived from the per-target results, which both have an operation.
		Assert.AreEqual(2, result.PreparedOperationCount);
		Assert.AreSequenceEqual([first, second], [.. result.TargetResults]);
		Assert.AreSequenceEqual([Document("first.lua"), Document("second.lua")], [.. result.ChangedDocumentUris]);
		Assert.IsEmpty(result.UnknownDocumentUris);
		Assert.IsEmpty(result.Issues);
		Assert.IsNull(result.Failure);
		Assert.AreSequenceEqual(changes, [.. result.Changes]);
	}

	[TestMethod]
	public void PartiallyAppliedFactory_ExposesThePartialMatrix()
	{
		var failure = new DocumentOperationFailure(DocumentReplacementFailureCodes.TargetApplicationFailed, "The store failed.");

		var target = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("first.lua"),
			ExpectedVersion = 4,
			ObservedVersion = null,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.StateUnknown,
			Failure = failure,
		};

		IReadOnlyList<DocumentReplacementChange> changes = CreateChanges(["second.lua"]);

		var result = DocumentReplacementResult.PartiallyApplied(
			targetResults: [target],
			changes,
			unknownDocumentUris: [Document("first.lua"), Document("FIRST.LUA")],
			failure,

			options: new DocumentStoreOptions
			{
				IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
			}
		);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);

		// The total is derived from the single target, so a caller cannot report a total that disagrees with its parts.
		Assert.AreEqual(1, result.PreparedOperationCount);
		Assert.AreSequenceEqual([target], [.. result.TargetResults]);
		Assert.AreSequenceEqual([Document("second.lua")], [.. result.ChangedDocumentUris]);

		// A case-sensitive policy keeps case variants distinct.
		Assert.AreSequenceEqual([Document("first.lua"), Document("FIRST.LUA")], [.. result.UnknownDocumentUris]);

		Assert.IsEmpty(result.Issues);
		Assert.AreSame(failure, result.Failure);
		Assert.AreSequenceEqual(changes, [.. result.Changes]);
	}

	[TestMethod]
	public void CanceledFactory_ExposesTheCanceledMatrix()
	{
		var target = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("first.lua"),
			ExpectedVersion = 4,
			ObservedVersion = null,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.NotApplied,
		};

		var result = DocumentReplacementResult.Canceled(targetResults: [target]);

		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Outcome);
		Assert.AreEqual(1, result.PreparedOperationCount);
		Assert.AreSequenceEqual([target], [.. result.TargetResults]);
		Assert.IsEmpty(result.ChangedDocumentUris);
		Assert.IsEmpty(result.UnknownDocumentUris);
		Assert.IsEmpty(result.Issues);
		Assert.IsNull(result.Failure);
		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	public void Changes_HoldsTheCapturedDocumentChanges()
	{
		var change = new DocumentReplacementChange
		{
			DocumentUri = Document("doc.lua"),
			BeforeContent = "before",
			AfterContent = "after",
			BeforeFileFormat = TestSnapshots.FileFormat,
			AfterFileFormat = TestSnapshots.FileFormat,
		};

		Assert.IsEmpty(DocumentReplacementResult.Applied(targetResults: [], changes: []).Changes);

		var result = DocumentReplacementResult.Applied(targetResults: [], changes: [change]);

		Assert.HasCount(1, result.Changes);
		Assert.AreEqual(Document("doc.lua"), result.Changes[0].DocumentUri);
	}

	[TestMethod]
	public void DocumentReplacementChange_IsValueEqualAndSupportsWithUpdates()
	{
		var change = new DocumentReplacementChange
		{
			DocumentUri = Document("doc.lua"),
			BeforeContent = "before",
			AfterContent = "after",
			BeforeFileFormat = TestSnapshots.FileFormat,
			AfterFileFormat = TestSnapshots.FileFormat,
		};

		var same = new DocumentReplacementChange
		{
			DocumentUri = Document("doc.lua"),
			BeforeContent = "before",
			AfterContent = "after",
			BeforeFileFormat = TestSnapshots.FileFormat,
			AfterFileFormat = TestSnapshots.FileFormat,
		};

		DocumentReplacementChange updated = change with { AfterContent = "updated" };

		Assert.AreEqual(change, same);
		Assert.AreEqual(change.GetHashCode(), same.GetHashCode());
		Assert.AreEqual(Document("doc.lua"), updated.DocumentUri);
		Assert.AreEqual("before", updated.BeforeContent);
		Assert.AreEqual("updated", updated.AfterContent);
		Assert.AreEqual(TestSnapshots.FileFormat, updated.AfterFileFormat);
	}

	[TestMethod]
	public void DocumentReplacementTargetResult_IsValueEqual()
	{
		var failure = new DocumentOperationFailure(DocumentReplacementFailureCodes.TargetNotChanged, "The target did not change.");

		var result = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("doc.lua"),
			ExpectedVersion = 4,
			ObservedVersion = 4,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.Applied,
			Failure = failure,
		};

		var same = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("doc.lua"),
			ExpectedVersion = 4,
			ObservedVersion = 4,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.Applied,
			Failure = failure,
		};

		Assert.AreEqual(result, same);
		Assert.AreEqual(result.GetHashCode(), same.GetHashCode());
	}

	[TestMethod]
	public void DocumentReplacementChange_WithNullDocumentId_Throws()
	{
		var change = new DocumentReplacementChange
		{
			DocumentUri = Document("doc.lua"),
			BeforeContent = "before",
			AfterContent = "after",
			BeforeFileFormat = TestSnapshots.FileFormat,
			AfterFileFormat = TestSnapshots.FileFormat,
		};

		Assert.ThrowsExactly<ArgumentNullException>(() => change with { DocumentUri = null! });
	}

	[TestMethod]
	public void DocumentReplacementChange_WithNullAfterContent_Throws()
	{
		var change = new DocumentReplacementChange
		{
			DocumentUri = Document("doc.lua"),
			BeforeContent = "before",
			AfterContent = "after",
			BeforeFileFormat = TestSnapshots.FileFormat,
			AfterFileFormat = TestSnapshots.FileFormat,
		};

		Assert.ThrowsExactly<ArgumentNullException>(() => change with { AfterContent = null! });
	}

	[TestMethod]
	public void DocumentReplacementTargetResult_WithNullDocumentId_Throws()
	{
		var result = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("doc.lua"),
			ExpectedVersion = 4,
			ObservedVersion = 4,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.Applied,
		};

		Assert.ThrowsExactly<ArgumentNullException>(() => result with { DocumentUri = null! });
	}

	[TestMethod]
	public void DocumentReplacementTarget_WithNullBeforeContent_Throws()
	{
		DocumentReplacementTarget target = CreateTarget();
		Assert.ThrowsExactly<ArgumentNullException>(() => target with { BeforeContent = null! });
	}

	[TestMethod]
	public void DocumentReplacementTarget_WithNullAfterContent_Throws()
	{
		DocumentReplacementTarget target = CreateTarget();
		Assert.ThrowsExactly<ArgumentNullException>(() => target with { AfterContent = null! });
	}

	[TestMethod]
	public void ApplicationResultFactories_NullCollectionsAndFailureAreRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentReplacementResult.Applied(targetResults: null!, changes: [])
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentReplacementResult.Applied(targetResults: [], changes: null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentReplacementResult.PartiallyApplied(targetResults: [], changes: [], unknownDocumentUris: [], failure: null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentReplacementResult.PartiallyApplied(
				targetResults: [],
				changes: [],
				unknownDocumentUris: null!,
				failure: new DocumentOperationFailure(DocumentReplacementFailureCodes.TargetNotChanged, "The target did not change.")
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentReplacementResult.PartiallyApplied(
				targetResults: [],
				changes: null!,
				unknownDocumentUris: [],
				failure: new DocumentOperationFailure(DocumentReplacementFailureCodes.TargetNotChanged, "The target did not change.")
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentReplacementResult.ValidationFailed(null!));
	}

	[TestMethod]
	public void AppliedFactory_DerivesPreparedOperationCountFromTargets()
	{
		var first = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("first.lua"),
			ExpectedVersion = 1,
			HasPreparedOperation = true,
			Outcome = DocumentReplacementTargetOutcome.Applied,
		};

		var second = new DocumentReplacementTargetResult
		{
			DocumentUri = Document("second.lua"),
			ExpectedVersion = 1,
			HasPreparedOperation = false,
			Outcome = DocumentReplacementTargetOutcome.NotApplied,
		};

		var result = DocumentReplacementResult.Applied(targetResults: [first, second], changes: []);

		Assert.AreEqual(1, result.PreparedOperationCount);
	}

	[TestMethod]
	public void Changes_CopiesCallerCollection()
	{
		var changes = new List<DocumentReplacementChange>
		{
			new()
			{
				DocumentUri = Document("doc.lua"),
				BeforeContent = "before",
				AfterContent = "after",
				BeforeFileFormat = TestSnapshots.FileFormat,
				AfterFileFormat = TestSnapshots.FileFormat,
			},
		};

		DocumentReplacementResult captured = DocumentReplacementResult.Applied(targetResults: [], changes);

		changes.Add(
			new DocumentReplacementChange
			{
				DocumentUri = Document("other.lua"),
				BeforeContent = "old",
				AfterContent = "new",
				BeforeFileFormat = TestSnapshots.FileFormat,
				AfterFileFormat = TestSnapshots.FileFormat,
			}
		);

		Assert.HasCount(1, captured.Changes);
		Assert.AreEqual(Document("doc.lua"), captured.Changes[0].DocumentUri);
		Assert.AreSequenceEqual([Document("doc.lua")], [.. captured.ChangedDocumentUris]);
	}

	private static DocumentReplacementTarget CreateTarget()
	{
		return new DocumentReplacementTarget
		{
			Identity = new(new DocumentKey(Guid.NewGuid()), Document("doc.lua"), 4),
			BeforeContent = "before",
			AfterContent = "after",
			BeforeFileFormat = TestSnapshots.FileFormat,
			AfterFileFormat = TestSnapshots.FileFormat,
		};
	}
}

using System.Collections.ObjectModel;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class WorkspaceDiagnosticsStoreTests
{
	private static readonly DocumentIdentityPolicy s_identityPolicy = new() { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };

	private static DocumentUri UriOf(string fileName) => TestDocumentUris.Of(TestPaths.Script(fileName));

	private static ReadOnlyCollection<WorkspaceDiagnostic> Set(params string[] messages)
	{
		return new ReadOnlyCollection<WorkspaceDiagnostic>([
			.. messages.Select(message => new WorkspaceDiagnostic(
				DiagnosticSeverity.Warning,
				message,
				new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1))
			)),
		]);
	}

	private static Protocol.PreviousResultIdPayload IdOf(string fileName, string value) => new(UriOf(fileName).ToString(), value);

	private static WorkspaceDiagnosticsStore CreateStore() => new(s_identityPolicy.Comparer);

	[TestMethod]
	public void Remove_ReturnsTheUriTheDocumentIsStoredUnderAndDropsItsResultId()
	{
		WorkspaceDiagnosticsStore store = CreateStore();
		DocumentUri stored = UriOf("Other.test");

		Assert.IsTrue(store.Replace(documentUri: stored, diagnostics: Set("Problem."), connectionGeneration: 1, resultId: IdOf("Other.test", "r1")));

		DocumentUri? removed = store.Remove(UriOf("other.test"));

		Assert.AreEqual(stored.ToString(), removed?.ToString());
		Assert.IsEmpty(store.ResultIds(connectionGeneration: 1));
		Assert.IsEmpty(store.Snapshot());
	}

	[TestMethod]
	public void Remove_OfADocumentThatListedNothingForgetsItsResultIdAndReturnsNull()
	{
		WorkspaceDiagnosticsStore store = CreateStore();

		Assert.IsFalse(
			store.Replace(documentUri: UriOf("other.test"), diagnostics: Set(), connectionGeneration: 1, resultId: IdOf("other.test", "r1"))
		);

		Assert.HasCount(1, store.ResultIds(connectionGeneration: 1));

		Assert.IsNull(store.Remove(UriOf("other.test")));
		Assert.IsEmpty(store.ResultIds(connectionGeneration: 1));
	}

	[TestMethod]
	public void Replace_KeepsTheResultIdOfTheSameConnectionAndDropsTheOneOfAnEndedConnection()
	{
		WorkspaceDiagnosticsStore store = CreateStore();

		store.Replace(documentUri: UriOf("other.test"), diagnostics: Set("Problem."), connectionGeneration: 1, resultId: IdOf("other.test", "r1"));

		Assert.IsTrue(store.Replace(UriOf("other.test"), Set("Changed."), connectionGeneration: 1));
		Assert.AreEqual("r1", Assert.ContainsSingle(store.ResultIds(connectionGeneration: 1)).Value);

		Assert.IsFalse(store.Replace(UriOf("other.test"), Set("Changed."), connectionGeneration: 2));
		Assert.IsEmpty(store.ResultIds(connectionGeneration: 1));
		Assert.IsEmpty(store.ResultIds(connectionGeneration: 2));
	}

	[TestMethod]
	public void RemoveEndedSessions_DropsWhatEarlierConnectionsReportedAndKeepsTheCurrentOnes()
	{
		WorkspaceDiagnosticsStore store = CreateStore();

		store.Replace(documentUri: UriOf("ended.test"), diagnostics: Set("Ended."), connectionGeneration: 1, resultId: IdOf("ended.test", "r1"));
		store.Replace(documentUri: UriOf("silent.test"), diagnostics: Set(), connectionGeneration: 1, resultId: IdOf("silent.test", "r2"));

		store.Replace(
			documentUri: UriOf("current.test"),
			diagnostics: Set("Current."),
			connectionGeneration: 2,
			resultId: IdOf("current.test", "r3")
		);

		IReadOnlyList<DocumentUri> dropped = store.RemoveEndedSessions(connectionGeneration: 2);

		Assert.EndsWith("ended.test", Assert.ContainsSingle(dropped).ToString());
		Assert.EndsWith("current.test", Assert.ContainsSingle(store.Snapshot()).Key.ToString());
		Assert.AreEqual("r3", Assert.ContainsSingle(store.ResultIds(connectionGeneration: 2)).Value);
	}

	[TestMethod]
	public void KeepDiagnostics_TakesTheNewResultIdAndLeavesTheListedSet()
	{
		WorkspaceDiagnosticsStore store = CreateStore();

		store.Replace(documentUri: UriOf("other.test"), diagnostics: Set("Problem."), connectionGeneration: 1, resultId: IdOf("other.test", "r1"));
		store.KeepDiagnostics(UriOf("other.test"), IdOf("other.test", "r2"), connectionGeneration: 1);

		Assert.AreEqual("Problem.", Assert.ContainsSingle(store.Snapshot()).Value[0].Message);
		Assert.AreEqual("r2", Assert.ContainsSingle(store.ResultIds(connectionGeneration: 1)).Value);
	}
}

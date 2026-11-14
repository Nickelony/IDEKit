using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class RenamePreparationResultTests
{
	[TestMethod]
	public void Renameable_CarriesThePreparationAndNoMessage()
	{
		var preparation = new RenamePreparation(new TextPositionRange(new TextPosition(0, 1), new TextPosition(0, 3)), "ab");

		RenamePreparationResult result = RenamePreparationResult.Renameable(preparation);

		Assert.AreEqual(RenamePreparationOutcome.Renameable, result.Outcome);
		Assert.AreSame(preparation, result.Preparation);
		Assert.IsNull(result.Message);
	}

	[TestMethod]
	public void Renameable_NullPreparation_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => RenamePreparationResult.Renameable(null!));

	[TestMethod]
	public void NotRenameable_CarriesTheMessageOfTheServer()
	{
		RenamePreparationResult result = RenamePreparationResult.NotRenameable("You cannot rename this element");

		Assert.AreEqual(RenamePreparationOutcome.NotRenameable, result.Outcome);
		Assert.AreEqual("You cannot rename this element", result.Message);
		Assert.IsNull(result.Preparation);
		Assert.IsNull(RenamePreparationResult.NotRenameable().Message);
	}

	[TestMethod]
	public void EachFactory_ClassifiesItsOutcome()
	{
		Assert.AreEqual(RenamePreparationOutcome.Unsupported, RenamePreparationResult.Unsupported().Outcome);
		Assert.AreEqual(RenamePreparationOutcome.Failed, RenamePreparationResult.Failed().Outcome);
		Assert.AreEqual(RenamePreparationOutcome.Canceled, RenamePreparationResult.Canceled().Outcome);
		Assert.AreEqual(RenamePreparationOutcome.NotRenameable, RenamePreparationResult.NotRenameable().Outcome);
	}

	[TestMethod]
	public void Results_CompareByValue()
	{
		Assert.AreEqual(RenamePreparationResult.Failed(), RenamePreparationResult.Failed());
		Assert.AreEqual(RenamePreparationResult.NotRenameable("x"), RenamePreparationResult.NotRenameable("x"));
		Assert.AreNotEqual(RenamePreparationResult.NotRenameable("x"), RenamePreparationResult.NotRenameable("y"));
		Assert.AreNotEqual(RenamePreparationResult.Failed(), RenamePreparationResult.Canceled());
	}

	[TestMethod]
	public async Task AProviderThatImplementsNoPreparation_AnswersUnsupported()
	{
		IRenameProvider provider = new RenameOnlyProvider();
		var request = new RenamePreparationRequest(TestDocumentUris.Of("doc.lua"), documentText: "text", symbolOffset: 0);

		Assert.AreEqual(RenamePreparationResult.Unsupported(), await provider.PrepareRenameAsync(request));
	}

	[TestMethod]
	public async Task AProviderThatImplementsNoPreparation_AnswersCanceledForACanceledToken()
	{
		IRenameProvider provider = new RenameOnlyProvider();
		var request = new RenamePreparationRequest(TestDocumentUris.Of("doc.lua"), documentText: "text", symbolOffset: 0);

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		Assert.AreEqual(RenamePreparationResult.Canceled(), await provider.PrepareRenameAsync(request, cancellation.Token));
	}

	[TestMethod]
	public void AProviderThatImplementsNoPreparation_RejectsANullRequest()
	{
		IRenameProvider provider = new RenameOnlyProvider();
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.PrepareRenameAsync(null!));
	}

	private sealed class RenameOnlyProvider : IRenameProvider
	{
		public Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<WorkspaceEdit?>(null);
	}
}

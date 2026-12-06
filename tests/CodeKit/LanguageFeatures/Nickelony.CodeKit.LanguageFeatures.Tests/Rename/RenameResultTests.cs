using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class RenameResultTests
{
	[TestMethod]
	public void Edited_CarriesTheEditAndNoMessage()
	{
		var edit = new WorkspaceEdit([]);

		RenameResult result = RenameResult.Edited(edit);

		Assert.AreEqual(RenameOutcome.Edited, result.Outcome);
		Assert.AreSame(edit, result.Edit);
		Assert.IsNull(result.Message);
	}

	[TestMethod]
	public void Edited_NullEdit_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => RenameResult.Edited(null!));

	[TestMethod]
	public void Rejected_CarriesTheMessageOfTheServer_AndNoEdit()
	{
		RenameResult result = RenameResult.Rejected("The new name is not a valid identifier");

		Assert.AreEqual(RenameOutcome.Rejected, result.Outcome);
		Assert.AreEqual("The new name is not a valid identifier", result.Message);
		Assert.IsNull(result.Edit);
	}

	[TestMethod]
	public void Rejected_WithoutAMessage_HasNone() => Assert.IsNull(RenameResult.Rejected().Message);

	[TestMethod]
	public void EachFactoryWithoutAnEdit_ClassifiesItsOutcome_AndCarriesNeitherAnEditNorAMessage()
	{
		(RenameResult Result, RenameOutcome Outcome)[] cases =
		[
			(RenameResult.NothingToChange(), RenameOutcome.NothingToChange),
			(RenameResult.Unsupported(), RenameOutcome.Unsupported),
			(RenameResult.Failed(), RenameOutcome.Failed),
			(RenameResult.Canceled(), RenameOutcome.Canceled),
			(RenameResult.FileOperationsWithheld(), RenameOutcome.FileOperationsWithheld),
		];

		foreach ((RenameResult result, RenameOutcome outcome) in cases)
		{
			Assert.AreEqual(outcome, result.Outcome);
			Assert.IsNull(result.Edit, outcome.ToString());
			Assert.IsNull(result.Message, outcome.ToString());
		}
	}

	[TestMethod]
	public void Results_CompareByValue()
	{
		Assert.AreEqual(RenameResult.Failed(), RenameResult.Failed());
		Assert.AreEqual(RenameResult.Rejected("no"), RenameResult.Rejected("no"));
		Assert.AreNotEqual(RenameResult.Rejected("no"), RenameResult.Rejected("never"));
		Assert.AreNotEqual(RenameResult.Failed(), RenameResult.Canceled());
	}
}

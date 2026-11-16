using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

public sealed partial class CompletionItemTests
{
	[TestMethod]
	public void LabelDetails_Unset_IsNull()
	{
		var item = new CompletionItem("label");
		Assert.IsNull(item.LabelDetails);
	}

	[TestMethod]
	public void LabelDetails_WithoutAnyText_ReadsAsNull()
	{
		var item = new CompletionItem("label")
		{
			LabelDetails = new CompletionLabelDetails { Detail = " ", Description = "" },
		};

		Assert.IsNull(item.LabelDetails);
	}

	[TestMethod]
	public void LabelDetails_Detail_KeepsTheLeadingSpaceAndDescriptionIsTrimmed()
	{
		var details = new CompletionLabelDetails { Detail = " (a, b)", Description = "  Module.lua  " };

		Assert.AreEqual(" (a, b)", details.Detail);
		Assert.AreEqual("Module.lua", details.Description);
	}

	[TestMethod]
	public void LabelDetails_ABlankPart_ReadsAsNull()
	{
		var details = new CompletionLabelDetails { Detail = "   ", Description = "int" };

		Assert.IsNull(details.Detail);
		Assert.AreEqual("int", details.Description);
	}

	[TestMethod]
	public void LabelDetails_TwoInstancesWithTheSameText_AreEqual()
	{
		Assert.AreEqual(
			new CompletionLabelDetails { Detail = "(a)", Description = "int" },
			new CompletionLabelDetails { Detail = "(a)", Description = "int" }
		);
	}

	[TestMethod]
	public void LabelDetails_EveryCopyOfTheItemKeepsThem()
	{
		var details = new CompletionLabelDetails { Detail = "(a)" };

		CompletionItem item = new CompletionItem("label") { LabelDetails = details }
			.WithRequestContext(1, 2)
			.WithoutTextEdit();

		Assert.AreSame(details, item.LabelDetails);
	}

	[TestMethod]
	public void WithResolvedContent_LabelDetailsOfTheResolvedItem_ReplaceTheCurrentOnes()
	{
		var item = new CompletionItem("label") { LabelDetails = new CompletionLabelDetails { Detail = "(old)" } };

		var resolved = new CompletionItem("label")
		{
			LabelDetails = new CompletionLabelDetails { Detail = "(new)", Description = "int" },
		};

		CompletionItem merged = item.WithResolvedContent(resolved);

		Assert.AreEqual("(new)", merged.LabelDetails?.Detail);
		Assert.AreEqual("int", merged.LabelDetails?.Description);
	}

	[TestMethod]
	public void WithResolvedContent_ResolvedItemWithoutLabelDetails_KeepsTheCurrentOnes()
	{
		var details = new CompletionLabelDetails { Detail = "(old)" };
		var item = new CompletionItem("label") { LabelDetails = details };

		CompletionItem merged = item.WithResolvedContent(new CompletionItem("label"));

		Assert.AreSame(item, merged);
		Assert.AreSame(details, merged.LabelDetails);
	}

	[TestMethod]
	public void WithResolvedContent_LabelDetailsAdoptedFromTheResolvedItem_WhenTheCurrentItemHasNone()
	{
		var item = new CompletionItem("label");
		var resolved = new CompletionItem("label") { LabelDetails = new CompletionLabelDetails { Description = "int" } };

		CompletionItem merged = item.WithResolvedContent(resolved);

		Assert.AreEqual("int", merged.LabelDetails?.Description);
	}
}

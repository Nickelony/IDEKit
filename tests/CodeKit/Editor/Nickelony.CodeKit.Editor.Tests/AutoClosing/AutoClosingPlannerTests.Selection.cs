using static Nickelony.CodeKit.Editor.Tests.AutoClosingPlannerTestHelpers;

namespace Nickelony.CodeKit.Editor.Tests;

public sealed partial class AutoClosingPlannerTests
{
	[TestMethod]
	public void TryPlanAction_IsWrappingSelection_WithWrappingPair_ReturnsInsertAction()
	{
		bool resolved = Resolve(text: "abcd", caretOffset: 3, input: "(", out AutoClosingAction action, wrappingSelection: true);

		Assert.IsTrue(resolved);
		Assert.AreEqual(AutoClosingActionKind.InsertClosingText, action.Kind);
		Assert.AreEqual(")", action.ClosingText);
	}

	[TestMethod]
	public void TryPlanAction_IsWrappingSelection_WithWrapDisabledPair_ReturnsFalse()
	{
		AutoClosingOptions options = CreateOptions(new AutoClosingPair("(", ")") { WrapSelection = false });

		bool resolved = Resolve(text: "abcd", caretOffset: 3, input: "(", action: out _, options, wrappingSelection: true);

		Assert.IsFalse(resolved);
	}

	[TestMethod]
	[DataRow(AutoClosingSurroundMode.LanguageDefined, "(", true, DisplayName = "LanguageDefinedWrapsBrackets")]
	[DataRow(AutoClosingSurroundMode.LanguageDefined, "\"", true, DisplayName = "LanguageDefinedWrapsQuotes")]
	[DataRow(AutoClosingSurroundMode.Quotes, "(", false, DisplayName = "QuotesDoesNotWrapBrackets")]
	[DataRow(AutoClosingSurroundMode.Quotes, "\"", true, DisplayName = "QuotesWrapsQuotes")]
	[DataRow(AutoClosingSurroundMode.Brackets, "(", true, DisplayName = "BracketsWrapsBrackets")]
	[DataRow(AutoClosingSurroundMode.Brackets, "\"", false, DisplayName = "BracketsDoesNotWrapQuotes")]
	[DataRow(AutoClosingSurroundMode.Never, "(", false, DisplayName = "NeverDoesNotWrapBrackets")]
	[DataRow(AutoClosingSurroundMode.Never, "\"", false, DisplayName = "NeverDoesNotWrapQuotes")]
	public void TryPlanAction_IsWrappingSelection_SurroundMode_SelectsTheWrappingKinds(AutoClosingSurroundMode mode, string input, bool expected)
	{
		AutoClosingOptions options = AutoClosingOptions.Default with { SurroundMode = mode };

		bool resolved = Resolve(text: "abcd", caretOffset: 3, input, action: out _, options, wrappingSelection: true);

		Assert.AreEqual(expected, resolved);
	}

	[TestMethod]
	public void TryPlanAction_IsWrappingSelection_SurroundModeNeverWidensAPairThatDoesNotWrap()
	{
		AutoClosingOptions options = CreateOptions(new AutoClosingPair("(", ")") { WrapSelection = false }) with
		{
			SurroundMode = AutoClosingSurroundMode.Brackets,
		};

		bool resolved = Resolve(text: "abcd", caretOffset: 3, input: "(", action: out _, options, wrappingSelection: true);

		Assert.IsFalse(resolved);
	}

	[TestMethod]
	public void TryPlanAction_SurroundModeNever_StillAutoClosesAtACollapsedCaret()
	{
		AutoClosingOptions options = AutoClosingOptions.Default with { SurroundMode = AutoClosingSurroundMode.Never };

		bool resolved = Resolve(text: "ab ", caretOffset: 3, input: "(", out AutoClosingAction action, options);

		Assert.IsTrue(resolved);
		Assert.AreEqual(AutoClosingActionKind.InsertClosingText, action.Kind);
	}

	[TestMethod]
	public void TryPlanAction_IsWrappingSelection_BypassesWordCharacterSuppression()
	{
		// Wrapping bypasses the collapsed-caret gates: the quote is inserted even after a word character.
		bool resolved = Resolve(text: "ab", caretOffset: 2, input: "\"", out AutoClosingAction action, wrappingSelection: true);

		Assert.IsTrue(resolved);
		Assert.AreEqual(AutoClosingActionKind.InsertClosingText, action.Kind);
	}

	[TestMethod]
	public void TryPlanAction_IsWrappingSelection_ClosingTokenTyped_ReturnsFalse()
	{
		// A wrapping request never resolves a skip or a closing-token action: the closing token replaces
		// the selection through normal text editing.
		bool resolved = Resolve(text: "abcd", caretOffset: 3, input: ")", action: out _, wrappingSelection: true);
		Assert.IsFalse(resolved);
	}

	[TestMethod]
	public void TryPlanAction_IsWrappingSelection_ClosingTokenOverExistingClosingText_ReturnsFalse()
	{
		// The same token over an existing closing text is a skip in the collapsed-caret path, which a
		// wrapping request never resolves either.
		AutoClosingOptions options = AutoClosingOptions.Default with
		{
			ClosingTextSkipTracking = AutoClosingTrackingMode.Always,
		};

		bool resolved = Resolve(text: ")", caretOffset: 0, input: ")", action: out _, options, wrappingSelection: true);

		Assert.IsFalse(resolved);
	}
}

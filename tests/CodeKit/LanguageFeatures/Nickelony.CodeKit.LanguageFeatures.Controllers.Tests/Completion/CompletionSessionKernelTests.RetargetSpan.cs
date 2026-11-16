using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Verifies how the kernel retargets a decision onto a word span that the host names,
/// in place of the configured locator.
/// </summary>
public sealed partial class CompletionSessionKernelTests
{
	[TestMethod]
	public void TryRetarget_ExplicitSpan_ReplacesTheLocatorAndMovesTheDecisionToTheSpan()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		// The locator would find no word at the caret, so only the explicit span can retarget the decision.
		var kernel = new CompletionSessionKernel(wordLocator: (_, _) => new CompletionWordSpan(string.Empty, new TextRange(9, 0)));

		bool retargeted = kernel.TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.re"),
			caretOffset: 9,
			currentWord: new CompletionWordSpan("re", new TextRange(7, 2)),
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(7, 2), result.ReplacementRange);
		Assert.AreSequenceEqual(["rep"], [.. result.Items!.Select(item => item.Label)]);
	}

	[TestMethod]
	public void TryRetarget_ExplicitSpanThatStartsElsewhere_DiscardsTheDecision()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.re"),
			caretOffset: 9,
			currentWord: new CompletionWordSpan("ring.re", new TextRange(2, 7)),
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsFalse(retargeted);
		Assert.AreEqual(default, result);
	}

	[TestMethod]
	public void TryRetarget_ExplicitSpanThatMissesTheCaret_Throws()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			new CompletionSessionKernel().TryRetarget(
				directive: decision,
				requestSnapshot: new StringTextSnapshot("string."),
				snapshot: new StringTextSnapshot("string.re"),
				caretOffset: 9,
				currentWord: new CompletionWordSpan("st", new TextRange(0, 2)),
				retargeted: out _
			)
		);

		Assert.AreEqual("currentWord", exception.ParamName);
	}

	[TestMethod]
	public void TryRetarget_ExplicitSpanOutsideTheSnapshot_Throws()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new CompletionSessionKernel().TryRetarget(
				directive: decision,
				requestSnapshot: new StringTextSnapshot("string."),
				snapshot: new StringTextSnapshot("string.re"),
				caretOffset: 9,
				currentWord: new CompletionWordSpan("re", new TextRange(7, 5)),
				retargeted: out _
			)
		);
	}
}

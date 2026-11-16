using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Markdown.Planning;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>
/// Pins the fallback of a block that fails to emit, driven with text elements so no toolkit element is needed.
/// </summary>
[TestClass]
public sealed class MarkdownBlockFallbackTests
{
	[TestMethod]
	public void Emit_EmitSucceeds_ReturnsTheElementWithoutReporting()
	{
		var logger = new RecordingLogger();

		string result = EmitBlock("text", EmitText, new MarkdownRenderOptions { Logger = logger });

		Assert.AreEqual("p:text", result);
		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void Emit_EmitFails_EmitsTheSourceLinesAsAParagraphAndReportsTheBlockOnce()
	{
		var logger = new RecordingLogger();

		string result = EmitBlock(
			"```lua\nx = 1\n\n```",
			plan => plan is MarkdownCodeBlockPlan ? throw new InvalidOperationException("emit failure") : EmitText(plan),
			new MarkdownRenderOptions { Logger = logger }
		);

		Assert.AreEqual("p:```lua|x = 1||```", result);

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(2003, entry.EventId.Id);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("MarkdownCodeBlock", entry.Message);
		Assert.AreEqual("emit failure", entry.ExceptionMessage);
	}

	[TestMethod]
	public void Emit_EmitFailsWithoutALogger_StillEmitsTheFallback()
	{
		Assert.AreEqual(
			"p:text",

			EmitBlock(
				"text",
				plan => plan is MarkdownParagraphPlan { SourceText: "text" } ? throw new InvalidOperationException() : EmitText(plan),
				null
			)
		);
	}

	[TestMethod]
	public void Emit_FallbackKeepsTheSpacingTheFailedPlanSuppressed()
	{
		MarkdownBlockPlan plan = PlanOf("text") with { SuppressVerticalSpacing = true };
		var emitted = new List<MarkdownBlockPlan>();

		MarkdownBlockFallback.Emit<string>(
			plan,
			theme: MarkdownRenderTheme.Default,
			options: MarkdownRenderOptions.Default,

			emit: current =>
			{
				emitted.Add(current);
				return emitted.Count == 1 ? throw new InvalidOperationException() : "done";
			}
		);

		var fallback = (MarkdownParagraphPlan)emitted[1];

		Assert.IsTrue(fallback.SuppressVerticalSpacing);
		Assert.AreEqual(MarkdownThickness.Below(MarkdownRenderTheme.Default.BlockSpacing), fallback.Margin);
	}

	[TestMethod]
	public void Emit_BlockWithoutSourceText_PropagatesTheFailureUnreported()
	{
		var logger = new RecordingLogger();
		MarkdownBlockPlan plan = PlanOf("text") with { SourceText = null };

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			MarkdownBlockFallback.Emit<string>(
				plan,
				theme: MarkdownRenderTheme.Default,
				options: new MarkdownRenderOptions { Logger = logger },
				emit: _ => throw new InvalidOperationException()
			)
		);

		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void Emit_FatalException_PropagatesUnreported()
	{
		var logger = new RecordingLogger();
		var options = new MarkdownRenderOptions { Logger = logger };

		Assert.ThrowsExactly<OutOfMemoryException>(() => EmitBlock("text", _ => throw new OutOfMemoryException(), options));
		Assert.ThrowsExactly<OperationCanceledException>(() => EmitBlock("text", _ => throw new OperationCanceledException(), options));
		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void Emit_FallbackFails_PropagatesTheSecondFailure()
	{
		int calls = 0;

		Assert.ThrowsExactly<ArgumentException>(() =>
			EmitBlock("text", _ => ++calls == 1 ? throw new InvalidOperationException() : throw new ArgumentException(), null)
		);
	}

	private static MarkdownBlockPlan PlanOf(string markdown)
	{
		return MarkdownRenderPlanner
			.Plan(
				MarkdownDocumentModelBuilder.Build(markdown, MarkdownRenderOptions.Default.SupportedHyperlinkSchemes),
				MarkdownRenderTheme.Default,
				MarkdownRenderOptions.Default
			)
			.Single();
	}

	private static string EmitText(MarkdownBlockPlan plan)
	{
		return plan is MarkdownParagraphPlan paragraph
			? "p:" + string.Concat(paragraph.Inlines.Select(inline => inline is MarkdownTextPlan text ? text.Text : "|"))
			: "other";
	}

	private static string EmitBlock(string markdown, Func<MarkdownBlockPlan, string> emit, MarkdownRenderOptions? options)
	{
		return MarkdownBlockFallback.Emit(
			plan: PlanOf(markdown),
			theme: MarkdownRenderTheme.Default,
			options: options ?? MarkdownRenderOptions.Default,
			emit
		);
	}
}

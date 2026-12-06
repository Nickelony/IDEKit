using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Markdown.Planning;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>
/// Pins the steps the Markdown renderers share around their emitters, driven with text trees so no toolkit element
/// is needed.
/// </summary>
[TestClass]
public sealed class MarkdownRenderPipelineTests
{
	[TestMethod]
	public void CreateContent_BlankContent_ReturnsTheEmptyFallbackWithoutParsing()
	{
		var emitted = new List<MarkdownDocumentModel>();

		string result = RenderContent("  \r\n\t ", model => RecordModel(emitted, model));

		Assert.AreEqual("fallback:", result);
		Assert.IsEmpty(emitted);
	}

	[TestMethod]
	public void CreateContent_Markdown_EmitsTheModelOfTheNormalizedContentIntoTheViewer()
	{
		var emitted = new List<MarkdownDocumentModel>();

		string result = RenderContent("first\r\n\r\nsecond", model => RecordModel(emitted, model));

		Assert.AreEqual("viewer:tree", result);
		Assert.HasCount(1, emitted);
		Assert.HasCount(2, emitted[0].Blocks);
	}

	[TestMethod]
	public void CreateContent_EmitFails_ReturnsTheFallbackOfTheNormalizedContentAndReportsTheFailure()
	{
		var logger = new RecordingLogger();

		string result = RenderContent(
			"a\r\nb",
			_ => throw new InvalidOperationException("emit failure"),
			new MarkdownRenderOptions { Logger = logger }
		);

		Assert.AreEqual("fallback:a\nb", result);

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(2000, entry.EventId.Id);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
	}

	[TestMethod]
	public void CreateContent_EmitFailsWithoutALogger_StillReturnsTheFallback() =>
		Assert.AreEqual("fallback:text", RenderContent("text", _ => throw new InvalidOperationException("emit failure")));

	[TestMethod]
	public void CreateContent_OutOfMemoryDuringEmit_PropagatesAndIsNotReported()
	{
		var logger = new RecordingLogger();
		var options = new MarkdownRenderOptions { Logger = logger };

		Assert.ThrowsExactly<OutOfMemoryException>(() => RenderContent("text", _ => throw new OutOfMemoryException(), options));
		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void CreateContent_CancellationDuringEmit_PropagatesAndIsNotReported()
	{
		var logger = new RecordingLogger();
		var options = new MarkdownRenderOptions { Logger = logger };

		Assert.ThrowsExactly<OperationCanceledException>(() => RenderContent("text", _ => throw new OperationCanceledException(), options));
		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void CreateContent_OptionsSchemes_DecideWhichPlannedLinksAreOpenable()
	{
		var emitted = new List<MarkdownDocumentModel>();

		var options = new MarkdownRenderOptions
		{
			SupportedLinkSchemes = new HashSet<string> { "ftp" },
			TryOpenLink = _ => true,
		};

		RenderContent("[a](ftp://host/file) [b](https://example.com)", model => RecordModel(emitted, model), options);

		MarkdownDocumentModel parsed = emitted.Single();
		var paragraph = (MarkdownParagraph)parsed.Blocks[0];

		Assert.AreSequenceEqual(["ftp://host/file", "https://example.com"], [.. paragraph.Inlines.OfType<MarkdownLink>().Select(link => link.Url)]);

		var planned = (MarkdownParagraphPlan)MarkdownRenderPlanner.Plan(parsed, MarkdownRenderTheme.Default, options).Single();
		Uri?[] targets = [.. planned.Inlines.OfType<MarkdownLinkPlan>().Select(link => link.OpenableUri)];

		Assert.AreSequenceEqual([new Uri("ftp://host/file"), null], targets);
	}

	[TestMethod]
	public void CreateContentTree_BlankContent_ReturnsTheEmptyTree() => Assert.AreEqual("empty", RenderTree(string.Empty));

	[TestMethod]
	public void CreateContentTree_Markdown_ReturnsTheEmittedTree() => Assert.AreEqual("tree", RenderTree("text"));

	[TestMethod]
	public void CreateContentTree_EmitFails_ReturnsThePlainTextTreeOfTheNormalizedContentAndReportsTheFailure()
	{
		var logger = new RecordingLogger();

		string result = RenderTree("a\r\nb", _ => throw new InvalidOperationException("emit failure"), new MarkdownRenderOptions { Logger = logger });

		Assert.AreEqual("plain:a\nb", result);
		Assert.AreEqual(2000, logger.Entries.Single().EventId.Id);
	}

	[TestMethod]
	public void CreatePlainTextContent_NormalizesTheLineTerminatorsAndNeverParses()
	{
		string result = MarkdownRenderPipeline.CreatePlainTextContent("# not a heading\r\nsecond\rthird", text => "fallback:" + text);
		Assert.AreEqual("fallback:# not a heading\nsecond\nthird", result);
	}

	[TestMethod]
	public void CreateContent_EmitterThatFallsBackPerBlock_KeepsTheBlocksAroundTheFailedOne()
	{
		var logger = new RecordingLogger();

		string result = RenderContent(
			"before\n\n```lua\nx = 1\n```\n\nafter",

			model =>
				string.Join(
					"+",

					MarkdownRenderPlanner
						.Plan(model, MarkdownRenderTheme.Default, MarkdownRenderOptions.Default)
						.Select(plan =>
							MarkdownBlockFallback.Emit(
								plan,
								theme: MarkdownRenderTheme.Default,
								options: new MarkdownRenderOptions { Logger = logger },

								emit: current =>
									current is MarkdownCodeBlockPlan ? throw new InvalidOperationException("emit failure") : EmitText(current)
							)
						)
				)
		);

		Assert.AreEqual("viewer:p:before+p:```lua|x = 1|```+p:after", result);
		Assert.AreEqual(2003, logger.Entries.Single().EventId.Id);
	}

	[TestMethod]
	public void CreateContentTree_EmphasisTenThousandLevelsDeep_PlansTheCappedModel()
	{
		const int Levels = 10_000;

		string result = RenderTree(new string('*', Levels) + "deep" + new string('*', Levels), PlanText);

		Assert.AreEqual("plan:deep", result);
	}

	[TestMethod]
	[DataRow("quote")]
	[DataRow("list")]
	[DataRow("link")]
	public void CreateContentTree_BlocksAndLinksTenThousandLevelsDeep_RenderTheTreeOrTheTextWithoutOverflowing(string shape)
	{
		const int Levels = 10_000;

		string content = shape switch
		{
			"quote" => string.Concat(Enumerable.Repeat("> ", Levels)) + "deep",
			"list" => string.Concat(Enumerable.Repeat("- ", Levels)) + "deep",
			_ => new string('[', Levels) + "deep" + new string(']', Levels) + "(https://example.com)",
		};

		string result = RenderTree(content, PlanText);

		Assert.IsTrue(result.StartsWith("plan:", StringComparison.Ordinal) || result.StartsWith("plain:", StringComparison.Ordinal), result);
		Assert.Contains("deep", result);
	}

	private static string PlanText(MarkdownDocumentModel model)
	{
		IReadOnlyList<MarkdownBlockPlan> plans = MarkdownRenderPlanner.Plan(model, MarkdownRenderTheme.Default, MarkdownRenderOptions.Default);

		var text = new System.Text.StringBuilder("plan:");
		var pending = new Stack<MarkdownBlockPlan>(plans.Reverse());

		while (pending.Count > 0)
		{
			MarkdownBlockPlan plan = pending.Pop();

			if (plan is MarkdownParagraphPlan paragraph)
			{
				AppendInlineText(text, paragraph.Inlines);
			}
			else if (plan is MarkdownQuotePlan quote)
			{
				foreach (MarkdownBlockPlan child in quote.Blocks.Reverse())
					pending.Push(child);
			}
			else if (plan is MarkdownListPlan list)
			{
				foreach (MarkdownBlockPlan child in list.Items.SelectMany(item => item.Blocks).Reverse())
					pending.Push(child);
			}
		}

		return text.ToString();
	}

	private static void AppendInlineText(System.Text.StringBuilder text, IReadOnlyList<MarkdownInlinePlan> inlines)
	{
		var pending = new Stack<MarkdownInlinePlan>(inlines.Reverse());

		while (pending.Count > 0)
		{
			switch (pending.Pop())
			{
				case MarkdownTextPlan textPlan:
					text.Append(textPlan.Text);
					break;

				case MarkdownEmphasisPlan emphasis:
					foreach (MarkdownInlinePlan child in emphasis.Inlines.Reverse())
						pending.Push(child);

					break;

				case MarkdownLinkPlan link:
					foreach (MarkdownInlinePlan child in link.Inlines.Reverse())
						pending.Push(child);

					break;
			}
		}
	}

	private static string EmitText(MarkdownBlockPlan plan)
	{
		return plan is MarkdownParagraphPlan paragraph
			? "p:" + string.Concat(paragraph.Inlines.Select(inline => inline is MarkdownTextPlan text ? text.Text : "|"))
			: "other";
	}

	private static string RecordModel(List<MarkdownDocumentModel> models, MarkdownDocumentModel model)
	{
		models.Add(model);
		return "tree";
	}

	private static string RenderContent(string content, Func<MarkdownDocumentModel, string>? emit = null, MarkdownRenderOptions? options = null)
	{
		return MarkdownRenderPipeline.CreateContent(
			content,
			options: options ?? MarkdownRenderOptions.Default,
			emit: emit ?? (_ => "tree"),
			createViewer: tree => "viewer:" + tree,
			createPlainText: text => "fallback:" + text
		);
	}

	private static string RenderTree(string content, Func<MarkdownDocumentModel, string>? emit = null, MarkdownRenderOptions? options = null)
	{
		return MarkdownRenderPipeline.CreateContentTree(
			content,
			options: options ?? MarkdownRenderOptions.Default,
			emit: emit ?? (_ => "tree"),
			createEmpty: () => "empty",
			createPlainText: text => "plain:" + text
		);
	}
}

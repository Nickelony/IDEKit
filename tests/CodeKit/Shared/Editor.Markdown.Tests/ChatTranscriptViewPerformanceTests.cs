using System.Diagnostics;
using Nickelony.CodeKit.Markdown.Transcripts;
#if AVALONIA
using Avalonia.Threading;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using System.Windows.Threading;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Measures the stream of an answer into a transcript view: every chunk updates the children of the message in view
/// and no chunk applies a template again, so the number of applied templates follows the elements in view and the time
/// follows the text that arrived.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class ChatTranscriptViewPerformanceTests
{
	private const int HistoryMessageCount = 300;
	private const int ChunkCount = 4_000;

	// A generous bound for a development machine under load: the measure is a smoke check that a chunk costs an update and no template.
	private static readonly TimeSpan s_streamBudget = TimeSpan.FromSeconds(20.0);

	public TestContext TestContext { get; set; } = null!;

	[TestMethod]
	public void Streaming_AnAnswerOverALongTranscript_AppliesTheTemplateOncePerElementInView()
	{
		(_, int elements, int templates) = Stream();

		Assert.IsLessThan(HistoryMessageCount, elements, "The list realizes the messages in view and not the whole transcript.");
		Assert.AreEqual(elements, templates, "Each element in view applied its template once, whatever the number of chunks.");
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void Streaming_AnAnswerOverALongTranscript_StaysWithinTheBudget()
	{
		(TimeSpan elapsed, _, _) = Stream();

		Assert.IsLessThan(s_streamBudget, elapsed, "A chunk updates the message and applies no template.");
	}

	private (TimeSpan Elapsed, int Elements, int Templates) Stream()
	{
		var transcript = new ChatTranscript();

		for (int index = 0; index < HistoryMessageCount; index++)
			transcript.AddMessage(index % 2 == 0 ? ChatRole.User : ChatRole.System, $"Message number {index}, with a few words of text.");

		ChatMessage answer = transcript.BeginAnswer();

		var view = new ChatTranscriptView
		{
			Width = 640.0,
			Height = 480.0,
			Transcript = transcript,
		};

		using HostWindow window = TestHost.ShowInHostWindow(view);

		Settle(window);

		// The first chunks build the first elements and warm up the layout.
		transcript.Append(answer, "Warm up.\n\n");
		Settle(window);

		long start = Stopwatch.GetTimestamp();

		for (int chunk = 0; chunk < ChunkCount; chunk++)
		{
			transcript.Append(answer, chunk % 25 == 24 ? "end of paragraph.\n\n" : $"word{chunk} ");

			if (chunk % 200 == 199)
				Settle(window);
		}

		transcript.Complete(answer);
		Settle(window);

		TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

		int elements = view.RealizedElements.Count;
		int templates = view.RealizedElements.Values.Sum(element => element.TemplateApplyCount);

		TestContext.WriteLine(
			$"{ChunkCount} chunks over {HistoryMessageCount} messages: {elapsed.TotalMilliseconds:F0} ms, {elements} elements in view, {templates} templates applied."
		);

		return (elapsed, elements, templates);
	}

	private static void Settle(HostWindow window)
	{
		for (int round = 0; round < 6; round++)
			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
	}
}

using Nickelony.CodeKit.Markdown.Transcripts;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the scripted answer that the chat panel of the sample streams: its approval step, its denial and its cancel.</summary>
[STATestClass]
public sealed class SampleChatTests
{
	private static async Task<bool> WaitAsync(Func<bool> condition)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(20);

		while (!condition() && DateTime.UtcNow < deadline)
			await Task.Delay(10);

		return condition();
	}

	[TestMethod]
	public async Task Start_AnApprovedToolCall_StreamsTheWholeAnswerAndCompletesIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				ChatTranscript transcript = workbench.Chat.Transcript;

				workbench.Chat.Start();

				Assert.IsTrue(await WaitAsync(() => transcript.Messages.Count == 2 && transcript.Messages[1].ToolCalls.Count == 1));

				ChatMessage answer = transcript.Messages[1];

				Assert.AreEqual(ChatRole.User, transcript.Messages[0].Role);
				Assert.AreEqual(ChatMessageState.Streaming, answer.State);
				Assert.AreEqual(ChatToolCallState.AwaitingApproval, answer.ToolCalls[0].State);
				Assert.IsTrue(answer.Markdown.ClosedBlocks.Any(block => block.Kind == StreamedMarkdownBlockKind.Code && block.Language == "lua"));

				transcript.Approve(answer.ToolCalls[0]);

				Assert.IsTrue(await WaitAsync(() => answer.State == ChatMessageState.Completed));
				Assert.AreEqual(ChatToolCallState.Completed, answer.ToolCalls[0].State);

				StringAssert.Contains(answer.Text, "## Summary");
				Assert.IsTrue(await WaitAsync(() => !workbench.Chat.IsStreaming));
			}
		);
	}

	[TestMethod]
	public async Task Start_ADeniedToolCall_GoesOnWithoutRunningIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				ChatTranscript transcript = workbench.Chat.Transcript;

				workbench.Chat.Start();

				Assert.IsTrue(await WaitAsync(() => transcript.Messages.Count == 2 && transcript.Messages[1].ToolCalls.Count == 1));

				transcript.Deny(transcript.Messages[1].ToolCalls[0]);

				Assert.IsTrue(await WaitAsync(() => transcript.Messages[1].State == ChatMessageState.Completed));
				Assert.AreEqual(ChatToolCallState.Denied, transcript.Messages[1].ToolCalls[0].State);

				StringAssert.Contains(transcript.Messages[1].Text, "I will not read the file again");
			}
		);
	}

	[TestMethod]
	public async Task RequestCancel_WhileTheAnswerStreams_StopsItAndKeepsTheText()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				ChatTranscript transcript = workbench.Chat.Transcript;

				workbench.Chat.Start();

				Assert.IsTrue(await WaitAsync(() => transcript.Messages.Count == 2 && transcript.Messages[1].Text.Length > 20));

				transcript.RequestCancel();

				Assert.IsTrue(await WaitAsync(() => transcript.Messages[1].State == ChatMessageState.Canceled));
				Assert.IsNotEmpty(transcript.Messages[1].Text);
				Assert.IsTrue(await WaitAsync(() => !workbench.Chat.IsStreaming));
			}
		);
	}

	[TestMethod]
	public async Task Start_WhileAnAnswerStreams_ChangesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.Chat.Start();
				workbench.Chat.Start();

				Assert.IsTrue(await WaitAsync(() => workbench.Chat.Transcript.Messages.Count == 2));

				workbench.Chat.Transcript.RequestCancel();

				Assert.IsTrue(await WaitAsync(() => !workbench.Chat.IsStreaming));
				Assert.AreEqual(2, workbench.Chat.Transcript.Messages.Count);
			}
		);
	}
}

using Nickelony.CodeKit.Markdown.Transcripts;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>
/// Covers the words a transcript view shows: the English defaults, the host's replacements and the refusal
/// of a blank label.
/// </summary>
[TestClass]
public sealed class ChatTranscriptLabelsTests
{
	[TestMethod]
	public void Default_IsEnglishAndEveryToolCallStateHasANote()
	{
		ChatTranscriptLabels labels = ChatTranscriptLabels.Default;

		Assert.AreEqual("You", labels.User);
		Assert.AreEqual("Assistant", labels.Assistant);

		foreach (ChatToolCallState state in Enum.GetValues<ChatToolCallState>())
			Assert.IsTrue(labels.ToolCallStates.ContainsKey(state), state.ToString());
	}

	[TestMethod]
	public void DescribeToolCallState_AStateWithoutAnEntry_ShowsItsName()
	{
		var labels = new ChatTranscriptLabels
		{
			ToolCallStates = new Dictionary<ChatToolCallState, string> { [ChatToolCallState.Running] = "laeuft" },
		};

		Assert.AreEqual("laeuft", labels.DescribeToolCallState(ChatToolCallState.Running));
		Assert.AreEqual("Denied", labels.DescribeToolCallState(ChatToolCallState.Denied));
	}

	[TestMethod]
	public void Properties_ABlankLabelOrANullDictionary_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new ChatTranscriptLabels { Stop = " " });
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChatTranscriptLabels { Approve = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChatTranscriptLabels { ToolCallStates = null! });
	}
}

namespace Nickelony.CodeKit.Chat.Tests;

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
	public void DescribeToolCallState_AStateWithoutAnEntry_KeepsItsEnglishDefault()
	{
		var labels = new ChatTranscriptLabels
		{
			ToolCallStates = new Dictionary<ChatToolCallState, string> { [ChatToolCallState.Running] = "laeuft" },
		};

		Assert.AreEqual("laeuft", labels.DescribeToolCallState(ChatToolCallState.Running));
		Assert.AreEqual("denied", labels.DescribeToolCallState(ChatToolCallState.Denied));
		Assert.AreEqual("waiting for your approval", labels.DescribeToolCallState(ChatToolCallState.AwaitingApproval));
	}

	[TestMethod]
	public void ToolCallStates_AHostEntry_ReplacesOnlyItsStateAndTheGetterAgreesWithDescribe()
	{
		var labels = new ChatTranscriptLabels
		{
			ToolCallStates = new Dictionary<ChatToolCallState, string> { [ChatToolCallState.Running] = "laeuft" },
		};

		Assert.HasCount(Enum.GetValues<ChatToolCallState>().Length, labels.ToolCallStates);

		foreach (ChatToolCallState state in Enum.GetValues<ChatToolCallState>())
			Assert.AreEqual(labels.ToolCallStates[state], labels.DescribeToolCallState(state), state.ToString());

		Assert.AreEqual("laeuft", labels.ToolCallStates[ChatToolCallState.Running]);
		Assert.AreEqual("done", labels.ToolCallStates[ChatToolCallState.Completed]);
	}

	[TestMethod]
	public void DescribeToolCallState_AStateTheDefaultsLack_ShowsItsName()
	{
		const ChatToolCallState unknown = (ChatToolCallState)99;

		Assert.AreEqual("99", ChatTranscriptLabels.Default.DescribeToolCallState(unknown));
	}

	[TestMethod]
	public void Properties_ABlankLabelOrANullDictionary_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new ChatTranscriptLabels { Stop = " " });
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChatTranscriptLabels { Approve = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChatTranscriptLabels { ToolCallStates = null! });

		Assert.ThrowsExactly<ArgumentException>(
			() => new ChatTranscriptLabels { ToolCallStates = new Dictionary<ChatToolCallState, string> { [ChatToolCallState.Running] = " " } }
		);
	}
}

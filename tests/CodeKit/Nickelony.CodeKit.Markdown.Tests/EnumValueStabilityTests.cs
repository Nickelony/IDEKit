using System.Globalization;
using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Markdown.Transcripts;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>Pins the numeric value of every member of the enums of the package, because a host can persist or log them.</summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void MarkdownCodeBlockFocusModeValues_AreStable()
	{
		AssertPinnedValues(
			(MarkdownCodeBlockFocusMode.None, 0),
			(MarkdownCodeBlockFocusMode.Focusable, 1),
			(MarkdownCodeBlockFocusMode.TabStop, 2)
		);
	}

	[TestMethod]
	public void MarkdownFlowDirectionValues_AreStable() =>
		AssertPinnedValues((MarkdownFlowDirection.LeftToRight, 0), (MarkdownFlowDirection.RightToLeft, 1));

	[TestMethod]
	public void MarkdownWideContentModeValues_AreStable() =>
		AssertPinnedValues((MarkdownWideContentMode.Clip, 0), (MarkdownWideContentMode.ScrollHorizontally, 1));

	[TestMethod]
	public void MarkdownColumnAlignmentValues_AreStable() =>
		AssertPinnedValues((MarkdownColumnAlignment.Left, 0), (MarkdownColumnAlignment.Center, 1), (MarkdownColumnAlignment.Right, 2));

	[TestMethod]
	public void MarkdownEmphasisKindValues_AreStable() =>
		AssertPinnedValues((MarkdownEmphasisKind.Bold, 0), (MarkdownEmphasisKind.Italic, 1), (MarkdownEmphasisKind.Strikethrough, 2));

	[TestMethod]
	public void ChatMessageStateValues_AreStable()
	{
		AssertPinnedValues(
			(ChatMessageState.Completed, 0),
			(ChatMessageState.Streaming, 1),
			(ChatMessageState.Canceled, 2),
			(ChatMessageState.Failed, 3)
		);
	}

	[TestMethod]
	public void ChatRoleValues_AreStable() =>
		AssertPinnedValues((ChatRole.User, 0), (ChatRole.Assistant, 1), (ChatRole.System, 2));

	[TestMethod]
	public void ChatToolCallStateValues_AreStable()
	{
		AssertPinnedValues(
			(ChatToolCallState.AwaitingApproval, 0),
			(ChatToolCallState.Approved, 1),
			(ChatToolCallState.Denied, 2),
			(ChatToolCallState.Running, 3),
			(ChatToolCallState.Completed, 4),
			(ChatToolCallState.Failed, 5),
			(ChatToolCallState.Canceled, 6)
		);
	}

	[TestMethod]
	public void ChatTranscriptChangeKindValues_AreStable()
	{
		AssertPinnedValues(
			(ChatTranscriptChangeKind.MessageAdded, 0),
			(ChatTranscriptChangeKind.TextAppended, 1),
			(ChatTranscriptChangeKind.MessageStateChanged, 2),
			(ChatTranscriptChangeKind.ToolCallAdded, 3),
			(ChatTranscriptChangeKind.ToolCallChanged, 4),
			(ChatTranscriptChangeKind.Cleared, 5)
		);
	}

	[TestMethod]
	public void StreamedMarkdownBlockKindValues_AreStable() =>
		AssertPinnedValues((StreamedMarkdownBlockKind.Text, 0), (StreamedMarkdownBlockKind.Code, 1));

	/// <summary>
	/// Pins every member of one enum exactly once: an added member, a renumbered member, a duplicated pin, or (for non-flags enums)
	/// a duplicated numeric value all fail the test.
	/// </summary>
	private static void AssertPinnedValues<TEnum>(params (TEnum Member, int Value)[] pinned)
		where TEnum : struct, Enum
	{
		TEnum[] members = Enum.GetValues<TEnum>();

		Assert.HasCount(members.Length, pinned, $"Every {typeof(TEnum).Name} member must be pinned exactly once.");

		var pinnedNames = new HashSet<string>(StringComparer.Ordinal);
		var pinnedValues = new HashSet<int>();

		foreach ((TEnum member, int value) in pinned)
		{
			string name = member.ToString();

			Assert.IsTrue(pinnedNames.Add(name), $"The {typeof(TEnum).Name} member {name} is pinned more than once.");
			Assert.AreEqual(value, Convert.ToInt32(member, CultureInfo.InvariantCulture), $"The value of {typeof(TEnum).Name}.{name} changed.");

			if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
				Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}

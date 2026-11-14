namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>Says what a change of a chat transcript did.</summary>
public enum ChatTranscriptChangeKind
{
	/// <summary>A message was added at the end.</summary>
	MessageAdded = 0,

	/// <summary>A chunk of text was appended to a message.</summary>
	TextAppended = 1,

	/// <summary>A message completed, failed or was canceled.</summary>
	MessageStateChanged = 2,

	/// <summary>A tool call was added to a message.</summary>
	ToolCallAdded = 3,

	/// <summary>The state or the result of a tool call changed.</summary>
	ToolCallChanged = 4,

	/// <summary>Every message was removed.</summary>
	Cleared = 5,
}

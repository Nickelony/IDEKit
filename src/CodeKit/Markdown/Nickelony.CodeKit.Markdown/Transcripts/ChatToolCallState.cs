namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>
/// Says where a tool call of an assistant message stands, from the approval of the person to its result.
/// </summary>
public enum ChatToolCallState
{
	/// <summary>The call waits for the person to approve or deny it.</summary>
	AwaitingApproval = 0,

	/// <summary>The person approved the call, or it needed no approval, and the host has not started it.</summary>
	Approved = 1,

	/// <summary>The person denied the call, so the host does not run it.</summary>
	Denied = 2,

	/// <summary>The host runs the call.</summary>
	Running = 3,

	/// <summary>The call ended with a result.</summary>
	Completed = 4,

	/// <summary>The call ended with an error, which the result text describes.</summary>
	Failed = 5,

	/// <summary>The stream ended before the call did.</summary>
	Canceled = 6,
}

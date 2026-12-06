namespace Nickelony.Toolkit.SingleInstance;

/// <summary>How the hand-over of a command line to the owning instance ended.</summary>
/// <remarks>
/// The enum can grow as a hand-over learns another way to end, so a host that switches over it keeps a default branch.
/// </remarks>
public enum SingleInstanceSendOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The owner received the arguments and acknowledged them.</summary>
	Delivered = 1,

	/// <summary>
	/// No owner answered before the timeout, such as when the owner exited since the lock was probed.
	/// </summary>
	Unavailable = 2,

	/// <summary>
	/// The connection broke, the owner refused the message, or the integrity of the server could not be read, for example because
	/// it hung up at once.
	/// </summary>
	Failed = 3,

	/// <summary>The token canceled the hand-over.</summary>
	Canceled = 4,

	/// <summary>
	/// A pipe of the name belongs to another user, to an elevated process of this user, or to a process of this user
	/// with a lower integrity level than this one trusts, so no owner this instance may reach runs.
	/// </summary>
	/// <remarks>
	/// No owner that this instance may reach causes this outcome, so the instance can start without the gate.
	/// </remarks>
	HeldByAnotherOwner = 5,
}

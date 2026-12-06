namespace Nickelony.Toolkit.OperationTracking;

/// <summary>Where an operation stands.</summary>
/// <remarks>
/// The enum can grow as the tracker learns another state of an operation, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum OperationState
{
	/// <summary>No operation reports this value; a snapshot built without a state reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The operation is running.</summary>
	Running = 1,

	/// <summary>The operation ended and succeeded.</summary>
	Completed = 2,

	/// <summary>The operation ended and failed.</summary>
	Failed = 3,

	/// <summary>The operation ended because it was canceled.</summary>
	Canceled = 4,
}

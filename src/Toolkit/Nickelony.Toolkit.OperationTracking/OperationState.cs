namespace Nickelony.Toolkit.OperationTracking;

/// <summary>Where an operation stands.</summary>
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

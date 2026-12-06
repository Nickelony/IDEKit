using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Contains the outcome of attaching a view to a document.</summary>
/// <param name="Outcome">The attach outcome.</param>
/// <param name="Failure">Explains an unavailable or failed attach, when the view can provide that detail.</param>
public sealed record DocumentViewOpenResult(DocumentViewOpenOutcome Outcome, DocumentOperationFailure? Failure = null);

/// <summary>Describes the outcome of attaching a view.</summary>
/// <remarks>
/// The enum can grow as an attach learns another way to end, so a host that switches over it keeps a default branch.
/// </remarks>
public enum DocumentViewOpenOutcome
{
	/// <summary>No outcome was recorded; a view never returns it, and the coordinator treats it as a failure.</summary>
	Unknown = 0,

	/// <summary>The view was attached.</summary>
	Opened = 1,

	/// <summary>The view was already attached.</summary>
	AlreadyOpen = 2,

	/// <summary>The view could not be attached; the coordinator closes the view afterwards.</summary>
	Unavailable = 3,
}

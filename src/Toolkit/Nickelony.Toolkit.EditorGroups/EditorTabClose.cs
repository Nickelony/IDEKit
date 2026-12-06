namespace Nickelony.Toolkit.EditorGroups;

/// <summary>Contains how a close of one or several tabs ended.</summary>
/// <param name="Outcome">How the close ended.</param>
/// <param name="ClosedTabs">
/// The tabs that left the layout, in the order they closed, which are empty when nothing closed.
/// </param>
/// <param name="DeclinedTab">
/// The tab that the host kept open, or <see langword="null"/> unless <paramref name="Outcome"/>
/// is <see cref="EditorTabCloseOutcome.Declined"/>.
/// </param>
/// <remarks>
/// A close that stops at a tab leaves the tabs after it open, and the tabs before it stay closed.
/// </remarks>
public sealed record EditorTabCloseResult(EditorTabCloseOutcome Outcome, IReadOnlyList<EditorTab> ClosedTabs, EditorTab? DeclinedTab = null)
{
	/// <summary>Whether every tab the rule chose is closed, which is also so when the rule chose none.</summary>
	public bool Succeeded => Outcome == EditorTabCloseOutcome.Closed;
}

/// <summary>Describes how a close of tabs ended.</summary>
/// <remarks>
/// The set is closed because a close ends with every chosen tab closed, at a tab the host kept, or canceled. A
/// <see langword="switch"/> over the outcome treats <see cref="Unknown"/> as a failure and needs no other default
/// branch.
/// </remarks>
public enum EditorTabCloseOutcome
{
	/// <summary>No outcome was recorded; a close never returns it.</summary>
	Unknown = 0,

	/// <summary>Every tab the rule chose closed, or the rule chose none.</summary>
	Closed = 1,

	/// <summary>The host kept a tab with unsaved text open, so the close stopped there.</summary>
	Declined = 2,

	/// <summary>The caller's token was canceled, or the closer was disposed, before the close finished.</summary>
	Canceled = 3,
}

/// <summary>
/// The host's answer to the question whether a tab that holds the last view of an unsaved document may close.
/// </summary>
/// <remarks>
/// The default value is <see cref="Keep"/>, so an answer that nothing set never loses text.
/// The set is closed because the answer of the host is to keep the tab or to close it.
/// </remarks>
public enum EditorTabCloseDecision
{
	/// <summary>Keep the tab open, which stops the close.</summary>
	Keep = 0,

	/// <summary>Close the tab, because the host saved the document or chose to drop its changes.</summary>
	Close = 1,
}

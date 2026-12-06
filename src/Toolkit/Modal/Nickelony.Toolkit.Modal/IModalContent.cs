namespace Nickelony.Toolkit.Modal;

/// <summary>
/// What the content of a modal tells the host that shows it: where the keyboard focus starts, and when to refresh before
/// Enter answers.
/// </summary>
/// <remarks>
/// A content that implements no member of this contract still works. The host then focuses the button with the default
/// role, or the modal itself when no button has it, and Enter clicks the default button as it is. Every member has a
/// default, and a member added after 1.0 arrives with a default too, so a content keeps compiling.
/// </remarks>
public interface IModalContent
{
	/// <summary>
	/// Moves the keyboard focus to the control of the content that should take it first, such as the first field of a form.
	/// </summary>
	/// <returns>
	/// <see langword="false"/> when the content has no such control, so the host focuses its default button instead,
	/// or the modal itself when it has none; the default is <see langword="false"/>.
	/// </returns>
	bool TryFocusInitial() => false;

	/// <summary>
	/// Invoked before Enter clicks the button with the default role, so the content brings the enabled state of that
	/// button up to date with the state of its fields; the default does nothing.
	/// </summary>
	void OnAccepting() { }
}

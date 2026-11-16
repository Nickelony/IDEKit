#if AVALONIA
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// A control of the host that a message box shows below its message, with the check that decides whether the box
/// can be accepted.
/// </summary>
/// <remarks>
/// <para>
/// The box lays the control out below the message and keeps its icon, buttons, theme,
/// Enter and Escape. While <see cref="Validate"/> returns a message, the message shows
/// below the control and the button with the default role, which is the accept button, stays disabled,
/// so Enter answers nothing either. A box whose buttons give none the default role gates nothing and still shows
/// the message.
/// </para>
/// <para>
/// The box runs the check when it opens and when a text, password, selection or toggle
/// change bubbles up from the control. A change that raises none of these, such as one a host makes in code,
/// is announced by <see cref="Revalidate"/>.
/// </para>
/// <para>
/// A control has one parent, so an input belongs to one box at a time: the box lets go of the control when it answers,
/// and the host reads the entered values from its control or its view model then, and can show the same input
/// in a later box.
/// </para>
/// </remarks>
public sealed class MessageBoxInput
{
	private Action? _revalidate;

	/// <summary>Creates an input from the control that holds the host's fields and the check of them.</summary>
	/// <param name="control">The control the box shows below its message, such as a panel of two fields.</param>
	/// <param name="validate">
	/// The check of the fields, which returns <see langword="null"/> when they are acceptable and otherwise the message
	/// that shows below the control; <see langword="null"/> accepts every state. An empty string refuses the state
	/// and shows no message. The check runs on the UI thread and must not throw.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="control"/> is <see langword="null"/>.</exception>
	public MessageBoxInput(Element control, Func<string?>? validate = null)
	{
		ArgumentNullException.ThrowIfNull(control);

		Control = control;
		Validate = validate;
	}

	/// <summary>The control that the box shows below its message.</summary>
	public Element Control { get; }

	/// <summary>The check of the control, or <see langword="null"/> when every state is acceptable.</summary>
	public Func<string?>? Validate { get; }

	/// <summary>
	/// Runs the check again, which a host calls after it changes its fields in code; it does nothing until a box shows
	/// the input.
	/// </summary>
	/// <remarks>
	/// Call it on the UI thread.
	/// </remarks>
	public void Revalidate() => _revalidate?.Invoke();

	/// <summary>
	/// Connects the input to the box that shows it, so a call of <see cref="Revalidate"/> reaches that box.
	/// </summary>
	internal void Attach(Action? revalidate) => _revalidate = revalidate;
}

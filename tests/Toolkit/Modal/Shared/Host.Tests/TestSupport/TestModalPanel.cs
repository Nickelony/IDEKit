#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows.Controls;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// The content of a test modal: a field and three buttons that complete a session, one for each role.
/// </summary>
/// <remarks>
/// The content counts the calls of the host, and starts the focus at the field when it is asked to.
/// </remarks>
internal sealed class TestModalPanel : StackPanel, IModalContent
{
	internal const string Accepted = "accepted";
	internal const string Canceled = "canceled";
	internal const string Other = "other";

	/// <summary>Creates the content over a session that its buttons complete.</summary>
	/// <param name="session">The session that a click of a button completes.</param>
	/// <param name="cancelRoles">The roles of the cancel button; defaults to the cancel role.</param>
	/// <param name="acceptRoles">The roles of the accept button; defaults to the default role.</param>
	internal TestModalPanel(
		ModalSession<string> session,
		ModalButtonRoles cancelRoles = ModalButtonRoles.Cancel,
		ModalButtonRoles acceptRoles = ModalButtonRoles.Default
	)
	{
		AcceptButton = CreateButton("Accept", acceptRoles, Accepted, session);
		OtherButton = CreateButton("Other", ModalButtonRoles.None, Other, session);
		CancelButton = CreateButton("Cancel", cancelRoles, Canceled, session);

		Children.Add(Field);
		Children.Add(AcceptButton);
		Children.Add(OtherButton);
		Children.Add(CancelButton);
	}

	internal TextBox Field { get; } = new();

	internal Button AcceptButton { get; }

	internal Button OtherButton { get; }

	internal Button CancelButton { get; }

	/// <summary>Whether the focus starts at the field, which a test clears to leave the choice to the host.</summary>
	internal bool FocusesField { get; set; }

	internal int FocusRequests { get; private set; }

	internal int AcceptingCalls { get; private set; }

	/// <inheritdoc/>
	bool IModalContent.TryFocusInitial()
	{
		FocusRequests++;
		return FocusesField && Field.Focus();
	}

	/// <inheritdoc/>
	void IModalContent.OnAccepting() => AcceptingCalls++;

	private static Button CreateButton(string text, ModalButtonRoles roles, string answer, ModalSession<string> session)
	{
		var button = new Button { Content = text };

		ModalButtonBehavior.SetRoles(button, roles);

		button.Click += (_, _) => session.TryComplete(answer);

		return button;
	}
}

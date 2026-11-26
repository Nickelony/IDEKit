#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Input;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies where the keyboard focus starts in a modal, in both presentations, from one source: a modal with no default
/// button keeps it off every button, because a focused button answers Enter.
/// </summary>
[STATestClass]
public sealed class ModalFocusTests
{
	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void WithNoDefaultButton_TheFocusRestsOnTheModalItself_SoEnterClicksNothing(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session, acceptRoles: ModalButtonRoles.None);

			Task<string> result = ModalTestHelpers.Show(owner, panel, session, caption: "Confirm", ModalTestHelpers.Options(mode));

			ModalTestHelpers.Pump(owner);

			var root = ModalTestHelpers.RootOf(owner, panel);
			Window focusScope = ModalTestHelpers.WindowOf(panel) ?? owner;

			Assert.AreSame(root, ModalTestHelpers.FocusedElementOf(focusScope));

			_ = ModalTestHelpers.RaiseKey(root, Key.Enter);

			Assert.IsFalse(result.IsCompleted, "No button has the default role, so Enter answers nothing.");

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void WithADefaultButton_TheFocusStartsAtThatButton(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, mode, out TestModalPanel panel, out ModalSession<string> session);

			ModalTestHelpers.Pump(owner);

			Assert.AreSame(panel.AcceptButton, ModalTestHelpers.FocusedElementOf(ModalTestHelpers.WindowOf(panel) ?? owner));

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}
}

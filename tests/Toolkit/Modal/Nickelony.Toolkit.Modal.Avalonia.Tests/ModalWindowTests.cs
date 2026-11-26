using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

/// <summary>Verifies how an Avalonia window of a modal takes its owner: a dialog needs one, and a window without one opens beside the others.</summary>
[STATestClass]
public sealed class ModalWindowTests
{
	[TestMethod]
	public void AModalWindowWithAnOwner_OpensAsADialogOverIt()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(
				owner,
				ModalPresentationMode.Window,
				out TestModalPanel panel,
				out ModalSession<string> session,
				options: ModalTestHelpers.Options(ModalPresentationMode.Window, isModal: true)
			);

			Window window = ModalTestHelpers.WindowOf(panel)!;

			Assert.IsTrue(window.IsVisible);
			Assert.AreSame(owner, window.Owner);
			Assert.IsFalse(result.IsCompleted, "The call returns before the dialog ends.");

			Assert.IsTrue(session.TryComplete("answered"));

			Assert.AreEqual("answered", ModalTestHelpers.Await(result));
			Assert.IsFalse(window.IsVisible);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AModalWindowWithNoOwner_OpensBesideTheOthers_AndBlocksNothing()
	{
		Task<string> result = ModalTestHelpers.Present(
			owner: null,
			ModalPresentationMode.Window,
			out TestModalPanel panel,
			out ModalSession<string> session,
			options: ModalTestHelpers.Options(ModalPresentationMode.Window, isModal: true)
		);

		Window window = ModalTestHelpers.WindowOf(panel)!;

		try
		{
			Assert.IsTrue(window.IsVisible);
			Assert.IsNull(window.Owner, "No window could own the dialog, so it is not one.");

			Assert.IsTrue(session.TryComplete("answered"));

			Assert.AreEqual("answered", ModalTestHelpers.Await(result));
		}
		finally
		{
			window.Close();
		}
	}
}

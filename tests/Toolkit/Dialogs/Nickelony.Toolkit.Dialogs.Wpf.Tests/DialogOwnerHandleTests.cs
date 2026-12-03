using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

/// <summary>
/// Verifies how a WPF dialog takes a native owner: the handle of one call wins over the handle of the service, which applies
/// when the call names none, and a dialog with no WPF owner opens as a window that the native window owns.
/// </summary>
[STATestClass]
public sealed class DialogOwnerHandleTests
{
	[TestMethod]
	public void TheHandleOfTheCall_OwnsTheWindowOfADialogWithNoWpfOwner()
	{
		Window native = DialogTestHelpers.ShowOwner();

		try
		{
			nint handle = new WindowInteropHelper(native).Handle;

			Window window = ShowToolWindow(DialogServiceOptions.Default, DialogOptions.Default with { OwnerHandle = handle }, out Action close);

			Assert.AreEqual(handle, new WindowInteropHelper(window).Owner);

			close();
		}
		finally
		{
			native.Close();
		}
	}

	[TestMethod]
	public void TheHandleOfTheService_AppliesWhenTheCallNamesNone_AndTheHandleOfTheCallWins()
	{
		Window serviceNative = DialogTestHelpers.ShowOwner();
		Window callNative = DialogTestHelpers.ShowOwner();

		try
		{
			nint serviceHandle = new WindowInteropHelper(serviceNative).Handle;
			nint callHandle = new WindowInteropHelper(callNative).Handle;

			DialogServiceOptions options = DialogServiceOptions.Default with
			{
				Modal = Nickelony.Toolkit.Modal.Wpf.ModalOptions.Default with { OwnerHandle = serviceHandle },
			};

			Window fromService = ShowToolWindow(options, DialogOptions.Default, out Action closeFirst);

			Assert.AreEqual(serviceHandle, new WindowInteropHelper(fromService).Owner);

			closeFirst();

			Window fromCall = ShowToolWindow(options, DialogOptions.Default with { OwnerHandle = callHandle }, out Action closeSecond);

			Assert.AreEqual(callHandle, new WindowInteropHelper(fromCall).Owner);

			closeSecond();
		}
		finally
		{
			callNative.Close();
			serviceNative.Close();
		}
	}

	[TestMethod]
	public void ADialogWithAWpfOwner_IgnoresTheHandle()
	{
		Window owner = DialogTestHelpers.ShowOwner();
		Window native = DialogTestHelpers.ShowOwner();

		try
		{
			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();
			nint handle = new WindowInteropHelper(native).Handle;

			Task<string> result = service.ShowAsync(new TestDialogViewModel(), dialog, DialogOptions.Default with { OwnerHandle = handle });

			Window window = DialogTestHelpers.WindowOfView(view!);

			Assert.AreSame(owner, window.Owner);
			Assert.AreEqual(new WindowInteropHelper(owner).Handle, new WindowInteropHelper(window).Owner);

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			native.Close();
			owner.Close();
		}
	}

	// Shows a tool window of a service whose resolver finds no WPF owner, so the handle is the only owner there is.
	private static Window ShowToolWindow(DialogServiceOptions serviceOptions, DialogOptions options, out Action close)
	{
		TestDialogView? view = null;

		var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
		var service = new DialogService(locator, new NoOwnerResolver(), serviceOptions);
		var dialog = new TestDialogViewModel();

		Task<string> result = service.ShowAsync(owner: null, dialog, options);

		close = () =>
		{
			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		};

		return DialogTestHelpers.WindowOfView(view!);
	}

	private sealed class NoOwnerResolver : IDialogOwnerResolver<Window>
	{
		public Window? Resolve(INotifyPropertyChanged viewModel) => null;
	}
}

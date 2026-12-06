#if AVALONIA
using Avalonia.Controls;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies how the standard resolver finds the window that shows a view model, from one source for both toolkits.</summary>
[STATestClass]
public sealed class DialogOwnerResolverTests
{
	[TestMethod]
	public void AWindowThatHoldsTheViewModelAsItsOwnDataContext_IsItsOwner()
	{
		Window window = DialogTestHelpers.ShowOwner();

		try
		{
			var viewModel = new TestDialogViewModel();

			window.DataContext = viewModel;

			Assert.AreSame(window, DialogOwnerResolver.Resolve([window], viewModel));
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void AViewInsideTheWindow_ThatHoldsTheViewModel_MakesTheWindowItsOwner()
	{
		Window first = DialogTestHelpers.ShowOwner();
		Window second = DialogTestHelpers.ShowOwner();

		try
		{
			var viewModel = new TestDialogViewModel();

			first.Content = new TextBlock();
			second.Content = new StackPanel { Children = { new Border { Child = new TextBlock { DataContext = viewModel } } } };

			DialogTestHelpers.Pump(second);

			Assert.AreSame(second, DialogOwnerResolver.Resolve([first, second], viewModel));
		}
		finally
		{
			first.Close();
			second.Close();
		}
	}

	[TestMethod]
	public void AViewModelThatNoWindowHolds_HasNoOwner()
	{
		Window window = DialogTestHelpers.ShowOwner();

		try
		{
			window.DataContext = new TestDialogViewModel();

			Assert.IsNull(DialogOwnerResolver.Resolve([window], new TestDialogViewModel()));
			Assert.IsNull(DialogOwnerResolver.Resolve([], new TestDialogViewModel()));
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheDialogOfAViewModel_ShowsInTheWindowThatHoldsItsOwner_AndItsOwnViewModelResolvesThatWindowToo()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var ownerViewModel = new TestDialogViewModel();

			owner.DataContext = ownerViewModel;

			var locator = new DialogViewLocator().Register<StubDialogViewModel>(() => new TestDialogView());
			var resolver = new DialogOwnerResolver(() => [owner]);
			var service = new DialogService(locator, resolver);
			var dialog = new StubDialogViewModel();

			Task<int> result = service.ShowDialogAsync(ownerViewModel, dialog, DialogOptions.Default with { Presentation = ModalPresentationMode.Overlay });

			Assert.HasCount(1, DialogTestHelpers.FramesIn(owner), "The dialog shows in the window that holds its owner.");
			Assert.AreSame(owner, resolver.Resolve(dialog), "A dialog that another dialog opens finds the window of the first.");

			dialog.Finish(1);

			Assert.AreEqual(1, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AServiceWithNoResolver_UsesTheResolverOfTheApplication_WhichResolvesNoWindowWhereTheApplicationHasNone()
	{
		Window window = DialogTestHelpers.ShowOwner();

		try
		{
			var viewModel = new TestDialogViewModel();

			window.DataContext = viewModel;

			Assert.IsNull(new DialogOwnerResolver().Resolve(viewModel), "The test application has no windows of its own for the resolver to search.");

			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			var service = new DialogService(locator);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowAsync(viewModel, dialog);

			Assert.IsEmpty(DialogTestHelpers.FramesIn(window), "A tool window is a window of its own.");
			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void AWindowOwnerCarrier_ResolvesItsWindow_WithNoSearch()
	{
		Window window = DialogTestHelpers.ShowOwner();

		try
		{
			var resolver = new DialogOwnerResolver(() => []);

			Assert.AreSame(window, resolver.Resolve(new DialogWindowOwner(window)));
			Assert.IsNull(resolver.Resolve(new TestDialogViewModel()), "A view model that is no carrier still needs a window that holds it.");
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheDialog_OfAWindowOwnerCarrier_ShowsInTheWindowOfTheCarrier_AndCloseAllEndsItByTheSameCarrier()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var carrier = new DialogWindowOwner(owner);
			var locator = new DialogViewLocator().Register<StubDialogViewModel>(() => new TestDialogView());
			var service = new DialogService(locator, new DialogOwnerResolver(() => []));
			var dialog = new StubDialogViewModel();

			Task<int> result = service.ShowDialogAsync(carrier, dialog, DialogOptions.Default with { Presentation = ModalPresentationMode.Overlay });

			Assert.HasCount(1, DialogTestHelpers.FramesIn(owner), "The dialog shows in the window that the carrier wraps.");
			Assert.AreEqual(1, service.CloseAll(carrier));
			Assert.AreEqual(dialog.DismissedResult, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AWindowOwnerCarrier_RejectsNull() => Assert.ThrowsExactly<ArgumentNullException>(() => new DialogWindowOwner(null!));

	[TestMethod]
	public void TheResolver_RejectsNull() => Assert.ThrowsExactly<ArgumentNullException>(() => new DialogOwnerResolver().Resolve(null!));
}

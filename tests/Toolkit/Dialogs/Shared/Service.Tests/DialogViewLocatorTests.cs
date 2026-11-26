#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies how the locator finds the view of a view model, from one source for both toolkits.</summary>
[STATestClass]
public sealed class DialogViewLocatorTests
{
	[TestMethod]
	public void ARegisteredFactory_CreatesANewViewForEachDialog()
	{
		var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());
		var dialog = new TestDialogViewModel();

		object first = locator.Locate(dialog);
		object second = locator.Locate(dialog);

		Assert.IsInstanceOfType<TestDialogView>(first);
		Assert.AreNotSame(first, second);
	}

	[TestMethod]
	public void ARegistrationByTypeArguments_CreatesTheViewWithItsPublicConstructor()
	{
		var locator = new DialogViewLocator().Register<TestDialogViewModel, PlainView>();

		Assert.IsInstanceOfType<PlainView>(locator.Locate(new TestDialogViewModel()));
	}

	[TestMethod]
	public void TheLookup_TakesTheExactTypeBeforeABaseTypeAndABaseTypeBeforeAnInterface()
	{
		var exact = new object();
		var baseType = new object();
		var contract = new object();

		var locator = new DialogViewLocator()
			.Register<IDialogViewModel<string>>(() => contract)
			.Register<DialogViewModelBase<string>>(() => baseType);

		Assert.AreSame(baseType, locator.Locate(new TestDialogViewModel()), "A base type is nearer than an interface.");
		Assert.AreSame(contract, locator.Locate(new StubStringDialogViewModel()));

		locator.Register<TestDialogViewModel>(() => exact);

		Assert.AreSame(exact, locator.Locate(new TestDialogViewModel()));
	}

	[TestMethod]
	public void ALaterRegistration_ReplacesTheEarlierOne()
	{
		var first = new object();
		var second = new object();

		var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => first).Register<TestDialogViewModel>(() => second);

		Assert.AreSame(second, locator.Locate(new TestDialogViewModel()));
	}

	[TestMethod]
	public void IsFramed_FollowsTheRegistration_AndIsTrueForATypeThatHasNone()
	{
		var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView(), framed: false);

		Assert.IsFalse(locator.IsFramed(typeof(TestDialogViewModel)));
		Assert.IsTrue(locator.IsFramed(typeof(StubDialogViewModel)));
	}

	[TestMethod]
	public void CanLocate_IsTrueForARegisteredTypeAndFalseForAnotherWithNoTemplate()
	{
		var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());

		Assert.IsTrue(locator.CanLocate(typeof(TestDialogViewModel)));
		Assert.IsFalse(locator.CanLocate(typeof(StubDialogViewModel)));
	}

	[TestMethod]
	public void ATypeWithNeitherARegistrationNorATemplate_FailsToLocate()
	{
		var locator = new DialogViewLocator();

		Assert.ThrowsExactly<InvalidOperationException>(() => locator.Locate(new StubDialogViewModel()));
	}

	[TestMethod]
	public void AFactoryThatReturnsAWindow_FailsToLocate_WithAMessageThatNamesTheView()
	{
		var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new Window());

		var exception = Assert.ThrowsExactly<InvalidOperationException>(() => locator.Locate(new TestDialogViewModel()));

		Assert.Contains(typeof(TestDialogViewModel).FullName!, exception.Message);
		Assert.Contains("is a window", exception.Message);
		Assert.Contains("content", exception.Message);
	}

	[TestMethod]
	public void AFactoryThatReturnsNull_FailsToLocate()
	{
		var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => null!);

		var exception = Assert.ThrowsExactly<InvalidOperationException>(() => locator.Locate(new TestDialogViewModel()));

		Assert.Contains("returned null", exception.Message);
	}

	[TestMethod]
	public void TheArguments_RejectNull()
	{
		var locator = new DialogViewLocator();

		Assert.ThrowsExactly<ArgumentNullException>(() => locator.Register<TestDialogViewModel>(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => locator.Locate(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => locator.CanLocate(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => locator.IsFramed(null!));
	}

	public sealed class PlainView;

	private sealed class StubStringDialogViewModel : IDialogViewModel<string>
	{
		event System.ComponentModel.PropertyChangedEventHandler? System.ComponentModel.INotifyPropertyChanged.PropertyChanged
		{
			add { }
			remove { }
		}

		public event EventHandler<CloseRequestedEventArgs<string>>? CloseRequested;

		public string DismissedResult => string.Empty;

		internal void Touch() => CloseRequested?.Invoke(this, new CloseRequestedEventArgs<string>(string.Empty));
	}
}

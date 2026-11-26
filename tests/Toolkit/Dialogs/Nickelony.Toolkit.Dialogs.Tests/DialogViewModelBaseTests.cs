using System.ComponentModel;
using System.Windows.Input;

namespace Nickelony.Toolkit.Dialogs.Tests;

[TestClass]
public sealed class DialogViewModelBaseTests
{
	[TestMethod]
	public void TheAcceptCommand_EndsTheDialogWithTheAcceptedResult_AndSkipsTheVeto()
	{
		var model = new TestDialogViewModel { Name = "Moat" };
		var requests = new List<string>();

		model.CloseRequested += (_, e) => requests.Add(e.Result);

		model.AcceptCommand.Execute(null);

		CollectionAssert.AreEqual(new[] { "accepted:Moat" }, requests);
		Assert.AreEqual(0, model.CanCloseCalls);
	}

	[TestMethod]
	public void TheCancelCommand_AsksTheVeto_AndEndsTheDialogWithTheDismissedResult()
	{
		var model = new TestDialogViewModel();
		var requests = new List<string>();

		model.CloseRequested += (_, e) => requests.Add(e.Result);

		model.CancelCommand.Execute(null);

		CollectionAssert.AreEqual(new[] { "dismissed" }, requests);
		Assert.AreEqual(1, model.CanCloseCalls);
	}

	[TestMethod]
	public void AVetoedCancel_KeepsTheDialogOpen()
	{
		var model = new TestDialogViewModel { AllowsClose = false };
		var requests = new List<string>();

		model.CloseRequested += (_, e) => requests.Add(e.Result);

		model.CancelCommand.Execute(null);

		Assert.IsEmpty(requests);
	}

	[TestMethod]
	public void AValidationError_DisablesAccept_AndClearingItEnablesAccept()
	{
		var model = new TestDialogViewModel();
		var changes = 0;

		model.AcceptCommand.CanExecuteChanged += (_, _) => changes++;

		model.Fail("Name", "The name is empty.");

		Assert.IsTrue(model.HasErrors);
		Assert.IsFalse(model.CanAccept);
		Assert.IsFalse(model.AcceptCommand.CanExecute(null));
		Assert.IsGreaterThan(0, changes);

		model.Fail("Name", null);

		Assert.IsFalse(model.HasErrors);
		Assert.IsTrue(model.AcceptCommand.CanExecute(null));
	}

	[TestMethod]
	public void TheErrorsOfAProperty_AreReportedThroughTheDataErrorContract()
	{
		var model = new TestDialogViewModel();
		var changed = new List<string?>();

		((INotifyDataErrorInfo)model).ErrorsChanged += (_, e) => changed.Add(e.PropertyName);

		model.Fail("Name", "The name is empty.");
		model.Fail("Size", "The size is negative.");

		CollectionAssert.AreEqual(new[] { "The name is empty." }, model.GetErrors("Name").Cast<string>().ToArray());
		Assert.HasCount(2, model.GetErrors(null).Cast<string>().ToArray());
		CollectionAssert.AreEqual(new[] { "Name", "Size" }, changed);

		model.FailAll("Name", []);

		Assert.IsEmpty(model.GetErrors("Name").Cast<string>().ToArray());
		Assert.IsTrue(model.HasErrors);
	}

	[TestMethod]
	public void ClearingAnErrorThatWasNeverSet_RaisesNothing()
	{
		var model = new TestDialogViewModel();
		var raised = 0;

		((INotifyDataErrorInfo)model).ErrorsChanged += (_, _) => raised++;

		model.Fail("Name", null);

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void ARuleOfTheState_DisablesAccept_UntilTheViewModelRefreshesIt()
	{
		var model = new TestDialogViewModel { RequiresName = true };

		Assert.IsFalse(model.AcceptCommand.CanExecute(null));

		model.Name = "Moat";

		Assert.IsTrue(model.AcceptCommand.CanExecute(null));
	}

	[TestMethod]
	public void WhileBusy_AcceptIsDisabledAndCancelStaysLive()
	{
		var model = new TestDialogViewModel();

		using IDisposable busy = model.Work();

		Assert.IsTrue(model.IsBusy);
		Assert.IsFalse(model.AcceptCommand.CanExecute(null));
		Assert.IsTrue(model.CancelCommand.CanExecute(null));

		busy.Dispose();

		Assert.IsFalse(model.IsBusy);
		Assert.IsTrue(model.AcceptCommand.CanExecute(null));
	}

	[TestMethod]
	public void CancelWhileBusy_CancelsTheWork_AndKeepsTheDialogOpenUntilASecondCancel()
	{
		var model = new TestDialogViewModel();
		var requests = new List<string>();

		model.CloseRequested += (_, e) => requests.Add(e.Result);

		IDisposable busy = model.Work();

		CancellationToken token = model.CurrentToken;

		model.CancelCommand.Execute(null);

		Assert.IsTrue(token.IsCancellationRequested);
		Assert.IsEmpty(requests);

		busy.Dispose();
		model.CancelCommand.Execute(null);

		CollectionAssert.AreEqual(new[] { "dismissed" }, requests);
	}

	[TestMethod]
	public void ACloseOfTheWindowWhileBusy_IsRefusedAndCancelsTheWork()
	{
		var model = new TestDialogViewModel();

		using IDisposable busy = model.Work();

		CancellationToken token = model.CurrentToken;

		Assert.IsFalse(((IDialogViewModel)model).CanClose());
		Assert.IsTrue(token.IsCancellationRequested);
	}

	[TestMethod]
	public void TheBusyToken_NeverCancelsWhileTheViewModelIsNotBusy()
	{
		var model = new TestDialogViewModel();

		Assert.IsFalse(model.CurrentToken.CanBeCanceled);
	}

	[TestMethod]
	public void ASecondBeginBusy_Throws()
	{
		var model = new TestDialogViewModel();

		using IDisposable busy = model.Work();

		Assert.ThrowsExactly<InvalidOperationException>(() => model.Work());
	}

	[TestMethod]
	public void ADisposedBusyScope_CannotEndTheBusyStateOfALaterScope()
	{
		var model = new TestDialogViewModel();

		IDisposable first = model.Work();

		first.Dispose();

		using IDisposable second = model.Work();

		first.Dispose();

		Assert.IsTrue(model.IsBusy);
	}

	[TestMethod]
	public void SetProperty_RaisesTheChangeOnceForANewValue_AndNothingForTheSameValue()
	{
		var model = new TestDialogViewModel();
		var names = new List<string?>();

		((INotifyPropertyChanged)model).PropertyChanged += (_, e) => names.Add(e.PropertyName);

		model.Name = "Moat";
		model.Name = "Moat";

		CollectionAssert.AreEqual(new[] { "Name" }, names);
	}

	[TestMethod]
	public void TheTitleAndTheTexts_StartEmpty_AndRaiseTheirChanges()
	{
		var model = new TestDialogViewModel();
		var names = new List<string?>();

		((INotifyPropertyChanged)model).PropertyChanged += (_, e) => names.Add(e.PropertyName);

		Assert.IsNull(model.Title);

		model.Title = "Rename";
		model.AcceptText = "Rename now";
		model.CancelText = "Keep";

		CollectionAssert.AreEqual(new[] { "Title", "AcceptText", "CancelText" }, names);
	}

	[TestMethod]
	public void AViewModelThatImplementsOnlyTheResultContract_GetsTheDefaultsOfEveryOtherMember()
	{
		IDialogViewModel<int> model = new MinimalDialogViewModel();

		Assert.IsNull(model.Title);
		Assert.IsNull(model.AcceptCommand);
		Assert.IsNull(model.CancelCommand);
		Assert.IsNull(model.AcceptText);
		Assert.IsNull(model.CancelText);
		Assert.IsFalse(model.IsBusy);
		Assert.IsTrue(model.CanClose());

		model.OnOpened();
		model.OnClosed();
	}

	private sealed class TestDialogViewModel : DialogViewModelBase<string>
	{
		private string _name = string.Empty;

		public TestDialogViewModel()
			: base(dismissedResult: "dismissed") { }

		public string Name
		{
			get => _name;
			set => SetProperty(ref _name, value);
		}

		public bool AllowsClose { get; init; } = true;

		public bool RequiresName { get; init; }

		public int CanCloseCalls { get; private set; }

		public CancellationToken CurrentToken => BusyCancellationToken;

		public IDisposable Work() => BeginBusy();

		public void Fail(string propertyName, string? message) => SetErrors(propertyName, message is null ? null : [message]);

		public void FailAll(string propertyName, string[] messages) => SetErrors(propertyName, messages);

		public override bool CanClose()
		{
			CanCloseCalls++;

			return !AllowsClose ? false : base.CanClose();
		}

		protected override string GetAcceptedResult() => $"accepted:{Name}";

		protected override bool CanAcceptCore() => !RequiresName || Name.Length > 0;
	}

	private sealed class MinimalDialogViewModel : IDialogViewModel<int>
	{
		event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
		{
			add { }
			remove { }
		}

		event EventHandler<CloseRequestedEventArgs<int>>? IDialogViewModel<int>.CloseRequested
		{
			add { }
			remove { }
		}

		int IDialogViewModel<int>.DismissedResult => -1;
	}
}

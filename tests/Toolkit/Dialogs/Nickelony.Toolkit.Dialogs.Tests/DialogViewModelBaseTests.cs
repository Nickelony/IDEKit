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
	public void AnOverrideOfCanClose_NeedsNoBusyCheck_BecauseTheBaseStopsTheWorkFirst()
	{
		var model = new TestDialogViewModel { OverridesWithoutBase = true };
		var requests = new List<string>();

		model.CloseRequested += (_, e) => requests.Add(e.Result);

		using IDisposable busy = model.Work();

		CancellationToken token = model.CurrentToken;

		model.CancelCommand.Execute(null);

		Assert.IsTrue(token.IsCancellationRequested);
		Assert.IsEmpty(requests);
		Assert.AreEqual(0, model.CanCloseCalls, "The busy state answers before the override is asked.");

		Assert.IsFalse(((IDialogViewModel)model).CanClose());
		Assert.AreEqual(0, model.CanCloseCalls);
	}

	[TestMethod]
	public void TheEndOfTheDialog_CancelsTheBusyWork_BeforeTheHookOfTheViewModelRuns()
	{
		var model = new TestDialogViewModel();

		using IDisposable busy = model.Work();

		CancellationToken token = model.CurrentToken;

		((IDialogViewModel)model).OnClosed();

		Assert.IsTrue(token.IsCancellationRequested);
		Assert.AreEqual(1, model.ClosedCalls);
		Assert.IsTrue(model.TokenWasCanceledWhenClosed, "The work is told to stop before the hook runs.");
	}

	[TestMethod]
	public void TheEndOfTheDialog_OfAViewModelThatIsNotBusy_RunsTheHookAndCancelsNothing()
	{
		var model = new TestDialogViewModel();

		((IDialogViewModel)model).OnClosed();

		Assert.AreEqual(1, model.ClosedCalls);
		Assert.IsFalse(model.TokenWasCanceledWhenClosed);
	}

	[TestMethod]
	public void TheBusyToken_NeverCancelsWhileTheViewModelIsNotBusy()
	{
		var model = new TestDialogViewModel();

		Assert.IsFalse(model.CurrentToken.CanBeCanceled);
	}

	[TestMethod]
	public void TheBusyToken_NeverTouchesTheSourceOfAScopeThatAWorkerDisposed_AndReadsAsNoneAfterTheScopeEnds()
	{
		var model = new TestDialogViewModel();

		IDisposable busy = model.Work();

		CancellationToken during = model.CurrentToken;

		Assert.IsTrue(during.CanBeCanceled);

		// The interleaving of a worker that disposes the source between the null check and the read of the token: the source is
		// disposed while the view model still holds it. The getter reads the stored token, so it never reaches the source.
		System.Reflection.FieldInfo field =
			typeof(DialogViewModelBase<string>).GetField("_busy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
			?? throw new InvalidOperationException("The busy field is missing.");

		((CancellationTokenSource?)field.GetValue(model))?.Dispose();

		Assert.AreEqual(during, model.CurrentToken);

		Task.Run(busy.Dispose).GetAwaiter().GetResult();

		Assert.AreEqual(CancellationToken.None, model.CurrentToken);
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
	public void AChangeFromAnotherThread_RaisesItsNotificationsOnTheThreadThatCreatedTheViewModel()
	{
		var context = new QueueSynchronizationContext();
		TestDialogViewModel model = CreateUnder(context);
		var raised = new List<(string Name, int ThreadId)>();

		((INotifyPropertyChanged)model).PropertyChanged += (_, e) => raised.Add(("property:" + e.PropertyName, Environment.CurrentManagedThreadId));
		((INotifyDataErrorInfo)model).ErrorsChanged += (_, e) => raised.Add(("errors:" + e.PropertyName, Environment.CurrentManagedThreadId));
		model.AcceptCommand.CanExecuteChanged += (_, _) => raised.Add(("command", Environment.CurrentManagedThreadId));

		Task.Run(() =>
			{
				model.Name = "Moat";
				model.Fail("Name", "The name is taken.");

				using IDisposable busy = model.Work();
			})
			.GetAwaiter()
			.GetResult();

		Assert.IsEmpty(raised, "Nothing is raised on the thread of the worker.");
		Assert.IsFalse(model.IsBusy, "The state changed at once.");
		Assert.IsTrue(model.HasErrors);

		context.RunPending();

		Assert.IsTrue(raised.All(entry => entry.ThreadId == Environment.CurrentManagedThreadId));
		Assert.Contains("property:Name", raised.Select(entry => entry.Name).ToArray());
		Assert.Contains("errors:Name", raised.Select(entry => entry.Name).ToArray());
		Assert.Contains("property:IsBusy", raised.Select(entry => entry.Name).ToArray());
		Assert.Contains("command", raised.Select(entry => entry.Name).ToArray());
	}

	[TestMethod]
	public void ABusyScopeThatAWorkerDisposes_RaisesTheEndOfTheBusyStateOnTheThreadThatCreatedTheViewModel()
	{
		var context = new QueueSynchronizationContext();
		TestDialogViewModel model = CreateUnder(context);
		IDisposable busy = model.Work();

		context.RunPending();

		var raised = new List<int>();

		model.AcceptCommand.CanExecuteChanged += (_, _) => raised.Add(Environment.CurrentManagedThreadId);

		Task.Run(busy.Dispose).GetAwaiter().GetResult();

		Assert.IsFalse(model.IsBusy);
		Assert.IsEmpty(raised);

		context.RunPending();

		Assert.IsNotEmpty(raised);
		Assert.IsTrue(raised.All(threadId => threadId == Environment.CurrentManagedThreadId));
	}

	[TestMethod]
	public void AChangeOnTheCreatingThread_IsRaisedAtOnce_AndAViewModelThatNoContextServedRaisesOnTheCallingThread()
	{
		var context = new QueueSynchronizationContext();
		TestDialogViewModel served = CreateUnder(context);
		var model = new TestDialogViewModel();
		var changes = 0;

		served.AcceptCommand.CanExecuteChanged += (_, _) => changes++;
		model.AcceptCommand.CanExecuteChanged += (_, _) => changes++;

		served.Name = "Moat";

		Assert.AreEqual(1, changes, "The creating thread raises at once, even when a context served the view model.");

		int workerThreadId = 0;

		model.AcceptCommand.CanExecuteChanged += (_, _) => workerThreadId = Environment.CurrentManagedThreadId;

		Task.Run(() => model.Name = "Moat").GetAwaiter().GetResult();

		Assert.AreNotEqual(0, workerThreadId, "With no context to post to, the notification runs on the calling thread.");
		Assert.AreNotEqual(Environment.CurrentManagedThreadId, workerThreadId);
		Assert.AreEqual(0, context.Pending);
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

	private static TestDialogViewModel CreateUnder(SynchronizationContext context)
	{
		SynchronizationContext? previous = SynchronizationContext.Current;

		SynchronizationContext.SetSynchronizationContext(context);

		try
		{
			return new TestDialogViewModel();
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}
	}

	private sealed class QueueSynchronizationContext : SynchronizationContext
	{
		private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

		public int Pending => _posted.Count;

		public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

		public void RunPending()
		{
			while (_posted.Count > 0)
			{
				(SendOrPostCallback callback, object? state) = _posted.Dequeue();

				callback(state);
			}
		}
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

		public bool OverridesWithoutBase { get; init; }

		public int CanCloseCalls { get; private set; }

		public int ClosedCalls { get; private set; }

		public bool TokenWasCanceledWhenClosed { get; private set; }

		public CancellationToken CurrentToken => BusyCancellationToken;

		public IDisposable Work() => BeginBusy();

		public void Fail(string propertyName, string? message) => SetErrors(propertyName, message is null ? null : [message]);

		public void FailAll(string propertyName, string[] messages) => SetErrors(propertyName, messages);

		public override bool CanClose()
		{
			CanCloseCalls++;

			if (OverridesWithoutBase)
				return true;

			return !AllowsClose ? false : base.CanClose();
		}

		protected override void OnClosedCore()
		{
			ClosedCalls++;
			TokenWasCanceledWhenClosed = CurrentToken.IsCancellationRequested;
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

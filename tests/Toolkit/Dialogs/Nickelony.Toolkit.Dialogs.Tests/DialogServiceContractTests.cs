using System.ComponentModel;

namespace Nickelony.Toolkit.Dialogs.Tests;

/// <summary>
/// Pins the scenario that the contract serves: a view model opens the dialogs of other view models through a service that a
/// test replaces, with no UI framework in the test.
/// </summary>
[TestClass]
public sealed class DialogServiceContractTests
{
	[TestMethod]
	public async Task AViewModel_ShowsADialogThroughTheService_AndAppliesTheResult()
	{
		var dialogs = new FakeDialogService { Answer = "Moat" };
		var shell = new ShellViewModel(dialogs);

		await shell.RenameAsync();

		Assert.AreEqual("Moat", shell.Name);
		Assert.AreSame(shell, dialogs.LastOwner);
		Assert.IsInstanceOfType<RenameViewModel>(dialogs.LastDialog);
	}

	[TestMethod]
	public async Task ADismissedDialog_LeavesTheNameAlone()
	{
		var dialogs = new FakeDialogService { Answer = null };
		var shell = new ShellViewModel(dialogs) { Name = "Keep" };

		await shell.RenameAsync();

		Assert.AreEqual("Keep", shell.Name);
	}

	[TestMethod]
	public async Task AViewModel_PicksAFileThroughTheService_AndReadsTheLocalPath()
	{
		var dialogs = new FakeDialogService { Picked = new PickerResult(["C:\\Samples\\a.wav"]) };
		var shell = new ShellViewModel(dialogs);

		await shell.ImportAsync();

		Assert.AreEqual("C:\\Samples\\a.wav", shell.ImportedPath);
		Assert.IsTrue(dialogs.LastOpenOptions!.AllowMultiple is false);
	}

	[TestMethod]
	public async Task ACanceledPicker_ImportsNothing()
	{
		var dialogs = new FakeDialogService { Picked = PickerResult.Canceled };
		var shell = new ShellViewModel(dialogs);

		await shell.ImportAsync();

		Assert.IsNull(shell.ImportedPath);
	}

	[TestMethod]
	public void AViewModel_EndsItsSession_ByClosingTheDialogsItOpened()
	{
		var dialogs = new FakeDialogService();
		var shell = new ShellViewModel(dialogs);

		shell.End();

		Assert.AreSame(shell, Assert.ContainsSingle(dialogs.ClosedOwners));
	}

	[TestMethod]
	public void AnOwnerResolver_MapsAViewModelToTheWindowThatShowsIt()
	{
		var window = new object();
		var shell = new ShellViewModel(new FakeDialogService());
		IDialogOwnerResolver<object> resolver = new FakeOwnerResolver(shell, window);

		Assert.AreSame(window, resolver.Resolve(shell));
		Assert.IsNull(resolver.Resolve(new ShellViewModel(new FakeDialogService())));
	}

	private sealed class ShellViewModel(IDialogService dialogs) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged
		{
			add { }
			remove { }
		}

		public string? Name { get; set; }

		public string? ImportedPath { get; private set; }

		public async Task RenameAsync()
		{
			string? name = await dialogs.ShowDialogAsync(owner: this, new RenameViewModel());

			if (name is not null)
				Name = name;
		}

		public void End() => dialogs.CloseAll(owner: this);

		public async Task ImportAsync()
		{
			PickerResult result = await dialogs.PickOpenFilesAsync(owner: this, OpenFilePickerOptions.Default with { Title = "Import" });

			ImportedPath = result.FirstPath;
		}
	}

	private sealed class RenameViewModel : DialogViewModelBase<string?>
	{
		public RenameViewModel()
			: base(dismissedResult: null) { }

		protected override string? GetAcceptedResult() => "unused";
	}

	private sealed class FakeDialogService : IDialogService
	{
		public object? Answer { get; init; }

		public PickerResult Picked { get; init; } = PickerResult.Canceled;

		public INotifyPropertyChanged? LastOwner { get; private set; }

		public object? LastDialog { get; private set; }

		public OpenFilePickerOptions? LastOpenOptions { get; private set; }

		public Task<TResult> ShowDialogAsync<TResult>(
			INotifyPropertyChanged? owner,
			IDialogViewModel<TResult> dialog,
			DialogOptions? options = null
		)
		{
			LastOwner = owner;
			LastDialog = dialog;

			return Task.FromResult(Answer is TResult answer ? answer : dialog.DismissedResult);
		}

		public Task<TResult> ShowAsync<TResult>(INotifyPropertyChanged? owner, IDialogViewModel<TResult> dialog, DialogOptions? options = null) =>
			ShowDialogAsync(owner, dialog, options);

		public bool Activate(INotifyPropertyChanged viewModel) => false;

		public bool Close(INotifyPropertyChanged viewModel) => false;

		public int CloseAll(INotifyPropertyChanged owner)
		{
			ClosedOwners.Add(owner);

			return 0;
		}

		public List<INotifyPropertyChanged> ClosedOwners { get; } = [];

		public Task<PickerResult> PickOpenFilesAsync(INotifyPropertyChanged? owner, OpenFilePickerOptions? options = null)
		{
			LastOpenOptions = options;

			return Task.FromResult(Picked);
		}

		public Task<PickerResult> PickSaveFileAsync(INotifyPropertyChanged? owner, SaveFilePickerOptions? options = null) =>
			Task.FromResult(Picked);

		public Task<PickerResult> PickFolderAsync(INotifyPropertyChanged? owner, FolderPickerOptions? options = null) => Task.FromResult(Picked);
	}

	private sealed class FakeOwnerResolver(INotifyPropertyChanged viewModel, object window) : IDialogOwnerResolver<object>
	{
		public object? Resolve(INotifyPropertyChanged candidate) => ReferenceEquals(candidate, viewModel) ? window : null;
	}
}

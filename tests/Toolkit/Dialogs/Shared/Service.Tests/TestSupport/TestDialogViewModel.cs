#if AVALONIA
namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// The view model of a test dialog: a name that must not be empty, a result built from it, and counters of the hooks that the
/// service calls.
/// </summary>
internal sealed class TestDialogViewModel : DialogViewModelBase<string>
{
	internal const string DismissedText = "dismissed";

	private string _name = "Moat";

	internal TestDialogViewModel()
		: base(dismissedResult: DismissedText) => Title = "Rename";

	internal string Name
	{
		get => _name;
		set
		{
			if (SetProperty(ref _name, value))
				SetErrors(nameof(Name), value.Length == 0 ? ["Enter a name."] : null);
		}
	}

	/// <summary>Whether the user may dismiss the dialog, which a test clears to keep it open.</summary>
	internal bool AllowsClose { get; set; } = true;

	internal int OpenedCalls { get; private set; }

	internal int ClosedCalls { get; private set; }

	internal int CanCloseCalls { get; private set; }

	/// <summary>Whether the busy work was told to stop when the service reported the close, which the hook reads.</summary>
	internal bool TokenWasCanceledWhenClosed { get; private set; }

	internal CancellationToken CurrentToken => BusyCancellationToken;

	internal IDisposable Work() => BeginBusy();

	/// <inheritdoc/>
	public override bool CanClose()
	{
		CanCloseCalls++;

		return AllowsClose && base.CanClose();
	}

	/// <inheritdoc/>
	public override void OnOpened() => OpenedCalls++;

	/// <inheritdoc/>
	protected override void OnClosedCore()
	{
		ClosedCalls++;
		TokenWasCanceledWhenClosed = CurrentToken.IsCancellationRequested;
	}

	/// <inheritdoc/>
	protected override string GetAcceptedResult() => $"accepted:{Name}";
}

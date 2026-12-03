using System.ComponentModel;

#if AVALONIA
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;
using DialogOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;
using DialogOwner = System.Windows.Window;

namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows the dialog of a view model in a window or as an overlay through <see cref="ModalPresenter"/>, returns its typed
/// result, and opens the pickers of the system.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The service finds the view of the view model with a <see cref="DialogViewLocator"/> and sets the view model as its data
/// context. A view that is framed is the content of a <see cref="DialogFrame"/>, which the service keeps in step with the
/// accept and cancel commands, the texts and the busy state of the view model.
/// </description>
/// </item>
/// <item>
/// <description>
/// The dialog ends when the view model raises <see cref="IDialogViewModel{TResult}.CloseRequested"/>, with the result it
/// gives. A window that the user closes asks <see cref="IDialogViewModel.CanClose"/> first and then ends with
/// <see cref="IDialogViewModel{TResult}.DismissedResult"/>, as does an owner that closes under an overlay.
/// </description>
/// </item>
/// <item>
/// <description>
/// A view model shows one dialog at a time, and a second call for it fails with <see cref="InvalidOperationException"/>.
/// The service keeps a shown view model, and the view model that opened it, until its dialog ends, so
/// <see cref="IDialogService.Activate"/>, <see cref="IDialogService.Close"/> and <see cref="IDialogService.CloseAll"/> find it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every call comes from the thread of the UI, and a task that a call returns completes on the context the caller had.
/// </description>
/// </item>
/// </list>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DialogsGuide.md">dialogs guide</see> covers the view
/// location, the frame, the owner and the pickers.
/// </remarks>
public sealed partial class DialogService : IDialogService
{
	private readonly DialogViewLocator _locator;
	private readonly IDialogOwnerResolver<DialogOwner> _ownerResolver;
	private readonly DialogServiceOptions _options;
	private readonly Dictionary<INotifyPropertyChanged, ShownEntry> _shown = new(ReferenceEqualityComparer.Instance);

	/// <summary>Creates a service over a view locator.</summary>
	/// <param name="locator">Finds the view of each dialog view model.</param>
	/// <param name="ownerResolver">
	/// Maps the owner view model of a call to its window, or <see langword="null"/> for a <see cref="DialogOwnerResolver"/>.
	/// </param>
	/// <param name="options">What every dialog starts from, or <see langword="null"/> for <see cref="DialogServiceOptions.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="locator"/> is <see langword="null"/>.</exception>
	public DialogService(
		DialogViewLocator locator,
		IDialogOwnerResolver<DialogOwner>? ownerResolver = null,
		DialogServiceOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(locator);

		_locator = locator;
		_ownerResolver = ownerResolver ?? new DialogOwnerResolver();
		_options = options ?? DialogServiceOptions.Default;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="dialog"/> is <see langword="null"/>.</exception>
	public Task<TResult> ShowDialogAsync<TResult>(INotifyPropertyChanged? owner, IDialogViewModel<TResult> dialog, DialogOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(dialog);

		return ShowCoreAsync(owner, dialog, options, isModal: true);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="dialog"/> is <see langword="null"/>.</exception>
	public Task<TResult> ShowAsync<TResult>(INotifyPropertyChanged? owner, IDialogViewModel<TResult> dialog, DialogOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(dialog);

		return ShowCoreAsync(owner, dialog, options, isModal: false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="viewModel"/> is <see langword="null"/>.</exception>
	public bool Activate(INotifyPropertyChanged viewModel)
	{
		ArgumentNullException.ThrowIfNull(viewModel);

		if (!_shown.TryGetValue(viewModel, out ShownEntry? shown))
			return false;

		DialogSeam.Activate(shown.Root);

		return true;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="viewModel"/> is <see langword="null"/>.</exception>
	public bool Close(INotifyPropertyChanged viewModel)
	{
		ArgumentNullException.ThrowIfNull(viewModel);

		if (!_shown.TryGetValue(viewModel, out ShownEntry? shown))
			return false;

		shown.Dismiss();

		return true;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
	public int CloseAll(INotifyPropertyChanged owner)
	{
		ArgumentNullException.ThrowIfNull(owner);

		HashSet<INotifyPropertyChanged> owners = new(ReferenceEqualityComparer.Instance) { owner };
		List<ShownEntry> closing = [];
		bool grew;

		// A dialog that a closing dialog opened belongs to the owner too, so the search runs until no dialog joins it.
		do
		{
			grew = false;

			foreach ((INotifyPropertyChanged dialog, ShownEntry entry) in _shown)
			{
				if (entry.Owner is { } entryOwner && owners.Contains(entryOwner) && !closing.Contains(entry))
				{
					closing.Add(entry);
					owners.Add(dialog);

					grew = true;
				}
			}
		}
		while (grew);

		// The dialogs end after the search, because an end that completes at once removes its entry from the shown ones.
		foreach (ShownEntry entry in closing)
			entry.Dismiss();

		return closing.Count;
	}

	private static async Task<TResult> CompleteAsync<TResult>(Task<TResult> shown, DialogRelease release)
	{
		bool ended = false;

		try
		{
			TResult result = await shown.ConfigureAwait(true);

			ended = true;

			return result;
		}
		finally
		{
			// The release tells the view model that its dialog closed, so it runs on the thread that showed the dialog. A dialog
			// whose window failed to open from the dispatcher faults the task and was never on screen, so it is not told.
			release(notify: ended);
		}
	}

	private DialogOwner? ResolveOwner(INotifyPropertyChanged? owner) => owner is null ? null : _ownerResolver.Resolve(owner);

	private Task<TResult> ShowCoreAsync<TResult>(
		INotifyPropertyChanged? owner,
		IDialogViewModel<TResult> dialog,
		DialogOptions? options,
		bool isModal
	)
	{
		ShowContext<TResult> prepared = Prepare(owner, dialog, options, isModal);
		Task<TResult> task;

		try
		{
			task = ModalPresenter.ShowAsync(ResolveOwner(owner), prepared.Content, prepared.Session, dialog.Title, prepared.Modal);
		}
		catch
		{
			prepared.Release(notify: false);
			throw;
		}

		return CompleteAsync(task, prepared.Release);
	}

	// Locates and frames the view, registers the dialog as shown, and gathers what the modal needs to show it.
	private ShowContext<TResult> Prepare<TResult>(
		INotifyPropertyChanged? owner,
		IDialogViewModel<TResult> dialog,
		DialogOptions? options,
		bool isModal
	)
	{
		if (_shown.ContainsKey(dialog))
			throw new InvalidOperationException("The view model has a dialog open already.");

		DialogOptions shown = options ?? _options.Dialog;

		(object view, bool isFramed) = _locator.LocateCore(dialog);

		DialogSeam.SetDataContext(view, dialog);

		DialogFrame? frame = null;
		object content = view;

		if (isFramed)
		{
			frame = new DialogFrame { Content = view };

			DialogSeam.SetDataContext(frame, dialog);

			content = frame;
		}

		var binding = new DialogSynchronizer(content, frame, dialog, _options.Labels);

		var session = new ModalSession<TResult>(dialog.DismissedResult);
		EventHandler<CloseRequestedEventArgs<TResult>> requested = (_, e) => session.TryComplete(e.Result);

		dialog.CloseRequested += requested;

		_shown[dialog] = new ShownEntry(Dismiss: () => session.TryDismiss(), Root: content, Owner: owner);

		void Release(bool notify)
		{
			dialog.CloseRequested -= requested;
			binding.Dispose();

			_ = _shown.Remove(dialog);

			if (notify)
				dialog.OnClosed();
		}

		ModalOptions modal = _options.Modal with
		{
			Presentation = isModal ? shown.Presentation : ModalPresentationMode.Window,
			IsModal = isModal,
			CanResize = shown.CanResize,
			MinWidth = shown.MinWidth,
			MinHeight = shown.MinHeight,
#if !AVALONIA
			OwnerHandle = shown.OwnerHandle != 0 ? shown.OwnerHandle : _options.Modal.OwnerHandle,
#endif // !AVALONIA
			CanClose = dialog.CanClose,
			Opened = dialog.OnOpened,
		};

		return new ShowContext<TResult>(content, session, modal, Release);
	}

	// Ends what the service keeps for a dialog, and tells the view model that its dialog closed when it was on screen.
	private delegate void DialogRelease(bool notify);

	private sealed record ShowContext<TResult>(object Content, ModalSession<TResult> Session, ModalOptions Modal, DialogRelease Release);

	private sealed record ShownEntry(Action Dismiss, object Root, INotifyPropertyChanged? Owner);
}

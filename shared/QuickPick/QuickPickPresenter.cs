using Nickelony.Toolkit.AsyncCoordination.Callbacks;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using IconImage = Avalonia.Media.IImage;
using PlacementTarget = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

#else
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using IconImage = System.Windows.Media.ImageSource;
using PlacementTarget = System.Windows.UIElement;

namespace Nickelony.Toolkit.QuickPick.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows the state of a <see cref="QuickPickController"/> as a popup near the top of a host element:
/// an input over a list of rows.
/// </summary>
/// <remarks>
/// <para>
/// The popup opens when the controller's session opens and closes when it ends. Typing sets the text
/// of the controller. The popup holds a <see cref="QuickPickBox"/>, whose theme and properties give it its look.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickGuide.md#the-popup">guide</see>
/// describes the keys, the click on a row and the end of the session.
/// </para>
/// <para>
/// Disposing the presenter closes its popup and detaches it from the controller; it does not end
/// the controller's session or dispose the controller, which the host disposes after the presenter.
/// The presenter must be created and used on the thread of its host element.
/// </para>
/// </remarks>
public sealed class QuickPickPresenter : IDisposable
{
	private const double HostMargin = 16.0;

	private readonly PlacementTarget _placementTarget;
	private readonly QuickPickController _controller;
	private readonly QuickPickPresenterHooks _hooks;
	private readonly Func<string, IconImage?>? _resolveIcon;

	private IDisposable? _inputSubscription;
	private IDisposable? _dismissSubscription;

	private IReadOnlyList<QuickPickRow>? _shownRows;
	private object? _focusBeforeOpen;

	private bool _isSyncingText;
	private bool _isDisposed;

	/// <param name="placementTarget">
	/// The element the popup is placed against, usually the content of the host window.
	/// </param>
	/// <param name="controller">The controller whose state the popup shows.</param>
	/// <param name="hooks">
	/// The hooks that change what a row draws, or <see langword="null"/> for the default rows.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="placementTarget"/> or <paramref name="controller"/> is <see langword="null"/>.
	/// </exception>
	public QuickPickPresenter(PlacementTarget placementTarget, QuickPickController controller, QuickPickPresenterHooks? hooks = null)
	{
		ArgumentNullException.ThrowIfNull(placementTarget);
		ArgumentNullException.ThrowIfNull(controller);

		_placementTarget = placementTarget;
		_controller = controller;
		_hooks = hooks ?? new QuickPickPresenterHooks();
		_resolveIcon = _hooks.ResolveIcon is null ? null : ResolveIcon;

		Box = new QuickPickBox();
		Popup = QuickPickSeam.CreatePopup(placementTarget, Box);

		_controller.Changed += HandleControllerChanged;

		if (_controller.State.IsOpen)
			Synchronize();
	}

	/// <summary>Whether the popup is open.</summary>
	public bool IsOpen { get; private set; }

	/// <summary>
	/// The control that draws the popup, whose properties and keys a host sets to give the popup its look.
	/// </summary>
	public QuickPickBox Box { get; }

	/// <summary>The popup that holds the box, which a test reads for its placement and its logical parent.</summary>
	internal Popup Popup { get; }

	/// <summary>The input the user types into.</summary>
	internal TextBox Input => Box.Input ?? throw new InvalidOperationException("The template of the box has no input.");

	/// <summary>The list of rows.</summary>
	internal ListBox List => Box.List ?? throw new InvalidOperationException("The template of the box has no list.");

	/// <summary>The bar that shows a slow query.</summary>
	internal ProgressBar BusyBar => Box.BusyBar ?? throw new InvalidOperationException("The template of the box has no busy bar.");

	/// <summary>The text that hints at the mode while the input is empty.</summary>
	internal TextBlock Placeholder => Box.PlaceholderPart ?? throw new InvalidOperationException("The template of the box has no placeholder.");

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_controller.Changed -= HandleControllerChanged;

		Close();
		QuickPickSeam.ReleasePopup(Popup);
	}

	private void HandleControllerChanged(object? sender, EventArgs e) => Synchronize();

	private IconImage? ResolveIcon(string iconKey)
	{
		return _hooks.ResolveIcon is { } resolve
			? CallbackContainment.RunOrDefault(() => resolve(iconKey), fallbackValue: null, reportFault: ReportHookFault)
			: null;
	}

	private void ReportHookFault(Exception exception)
	{
		try
		{
			_hooks.ReportFault?.Invoke(exception);
		}
		catch (Exception)
		{
			// A reporter that throws has nowhere left to report to, and a fault of the hook must not escape into the list.
		}
	}

	private void Synchronize()
	{
		if (_isDisposed)
			return;

		QuickPickPresentationState state = _controller.State;

		if (!state.IsOpen)
		{
			Close();
			return;
		}

		if (!IsOpen && !Open())
			return;

		SynchronizeText(state);

		if (!ReferenceEquals(_shownRows, state.Rows))
		{
			_shownRows = state.Rows;
			Box.Rows = [.. state.Rows.Select(row => new QuickPickRowModel(row, _resolveIcon))];
		}

		Box.IsBusy = state.IsBusy;
		Box.SetActiveRow(state.ActiveRowIndex);
	}

	private void SynchronizeText(QuickPickPresentationState state)
	{
		Box.Placeholder = state.Placeholder;

		// Typing reaches the controller through the input, so only a text the controller set itself, such as the prefix of a mode that
		// the user picked from the list of modes, differs here.
		if (Box.Input is not { } input || (input.Text ?? string.Empty) == state.Text)
			return;

		_isSyncingText = true;

		try
		{
			input.Text = state.Text;
			input.CaretIndex = state.Text.Length;
		}
		finally
		{
			_isSyncingText = false;
		}
	}

	private bool Open()
	{
		_focusBeforeOpen = QuickPickSeam.GetFocusedElement(_placementTarget);

		// A host that is narrower than the box gets a narrower box, and a host that has not been measured gets the width of the box.
		double room = QuickPickSeam.GetWidth(_placementTarget) - (2.0 * HostMargin);

		Box.MaxWidth = room > 0.0 ? room : double.PositiveInfinity;
		QuickPickSeam.SetTopOffset(Popup, Box.TopOffset);
		Popup.IsOpen = true;

		// A host that is not in a window refuses to open the popup, and the session then has nothing to show.
		if (!Popup.IsOpen)
		{
			_focusBeforeOpen = null;
			_controller.Dismiss();

			return false;
		}

		IsOpen = true;

		// The box gets its template when the popup shows it, and a host that lacks the theme leaves the box without parts and without behavior.
		Box.ApplyTemplate();

		if (Box.Input is { } input && Box.List is { } list)
		{
			_inputSubscription = QuickPickSeam.SubscribeInput(
				input,
				list,
				keyDown: HandleKey,
				textChanged: HandleTextChanged,
				rowClicked: HandleRowClicked
			);

			QuickPickSeam.FocusInput(input);
		}

		_dismissSubscription = QuickPickSeam.SubscribeDismissal(_placementTarget, Popup, _controller.Dismiss);

		return true;
	}

	private void Close()
	{
		if (!IsOpen)
			return;

		// The subscriptions end first, so closing the popup raises nothing that dismisses the session again.
		IsOpen = false;

		_inputSubscription?.Dispose();
		_dismissSubscription?.Dispose();

		_inputSubscription = null;
		_dismissSubscription = null;

		Popup.IsOpen = false;
		Box.Rows = null;

		_shownRows = null;

		if (Box.Input is { } input)
		{
			_isSyncingText = true;

			try
			{
				input.Text = string.Empty;
			}
			finally
			{
				_isSyncingText = false;
			}
		}

		QuickPickSeam.RestoreFocus(_focusBeforeOpen, _placementTarget);
		_focusBeforeOpen = null;
	}

	private bool HandleKey(Key key, bool openToSide)
	{
		int page = Box.MaxVisibleRows;

		switch (key)
		{
			case Key.Down:
				_controller.MoveActiveRow(1);
				return true;

			case Key.Up:
				_controller.MoveActiveRow(-1);
				return true;

			case Key.PageDown:
				_controller.MoveActiveRow(page, wrap: false);
				return true;

			case Key.PageUp:
				_controller.MoveActiveRow(-page, wrap: false);
				return true;

			case Key.Enter:
				// The controller contains the failures of the provider, so the task needs no observer.
				_ = _controller.AcceptAsync(openToSide);
				return true;

			case Key.Escape:
				_controller.Dismiss();
				return true;

			default:
				return false;
		}
	}

	private void HandleTextChanged()
	{
		if (!_isSyncingText)
			_controller.SetText(Box.Input?.Text ?? string.Empty);
	}

	private void HandleRowClicked(int rowIndex, bool openToSide)
	{
		IReadOnlyList<QuickPickRow> rows = _controller.State.Rows;

		if (rowIndex < 0 || rowIndex >= rows.Count || !rows[rowIndex].IsSelectable)
			return;

		_controller.SetActiveRow(rowIndex);
		_ = _controller.AcceptAsync(openToSide);
	}
}

using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text.Validation;
#if AVALONIA
using AvaloniaEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Creates, shows, and closes the completion popups of a single text area, so at most one popup is tracked at a time.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Creating a new popup closes the popup created or tracked by an earlier call, and a popup is tracked
/// only while it is shown.
/// </description>
/// </item>
/// <item>
/// <description>
/// The <see cref="CompletionPresenter"/> of the text area owns the presenter, and it creates and shows
/// popups through it. So every shown popup went through the configuration pipeline (sizing, tooltip, popup hook,
/// and click selection), and the reported presentation state stays truthful.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host observes the tracked popup through <see cref="IsPopupOpen"/>,
/// learns about closures through <see cref="PopupClosed"/>, and can close the popup with <see cref="Close"/>.
/// Popup creation and showing are not part of the public surface.
/// </description>
/// </item>
/// <item>
/// <description>
/// The presenter must be created and used on the thread that owns <see cref="TextArea"/>, because it creates and shows
/// the editor's completion popups and subscribes to their events directly.
/// </description>
/// </item>
/// <item>
/// <description>
/// It holds only the popup it created or tracks, plus the closed-handler subscription it installs.
/// <see cref="Close"/> is safe to call, and the presenter remains usable before and after the popup closes.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class CompletionPopupPresenter
{
	/// <summary>The name that assistive technology reads for the list of the completion popup.</summary>
	internal const string ListAutomationName = "Completions";

	private readonly TextArea _textArea;
	private readonly Action<CompletionPopup> _showPopup;

	private EventHandler? _closedHandler;
	private CompletionPopup? _createdPopup;

	/// <param name="textArea">The text area completion popups are created for.</param>
	/// <param name="showPopup">
	/// Shows a created popup, or <see langword="null"/> to use the editor's own <c>Show</c>. A test replaces
	/// it to force the show-failure rollback, which the engine cannot reproduce through its public surface:
	/// a shown popup reopens instead of throwing when shown again.
	/// </param>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	internal CompletionPopupPresenter(TextArea textArea, Action<CompletionPopup>? showPopup = null)
	{
		// The presenter creates and shows the text area's completion popups and subscribes to their events
		// directly, so creating it off the text area's thread is a caller error.
		textArea.Dispatcher.VerifyAccess();

		_textArea = textArea;
		_showPopup = showPopup ?? (static popup => popup.Show());
	}

	/// <summary>
	/// Raised on the text area's thread when the shown popup closes,
	/// whatever the cause (the popup itself, a replacement, or <see cref="Close"/>), after it stops being tracked,
	/// exactly once per shown popup.
	/// </summary>
	/// <remarks>
	/// A popup that was created but never shown does not raise the event. A throwing subscriber propagates to whoever
	/// closed the popup, exactly like a throwing host callback on the close path.
	/// </remarks>
	public event EventHandler? PopupClosed;

	/// <summary>The currently tracked completion popup, or <see langword="null"/> when none is tracked.</summary>
	/// <remarks>
	/// A popup is tracked only while it is shown; a created-but-never-shown popup, a closed popup, and the popup
	/// <see cref="Close"/> closes are not reported. The owning <see cref="CompletionPresenter"/>'s disposal
	/// closes the tracked popup, so this is <see langword="null"/> afterwards as well. This is the engine-typed
	/// accessor used internally; a host observes the neutral <see cref="IsPopupOpen"/>.
	/// </remarks>
	internal CompletionPopup? ActivePopup { get; private set; }

	/// <summary>
	/// Whether a completion popup is currently tracked; a popup is tracked only after a successful show.
	/// </summary>
	public bool IsPopupOpen => ActivePopup is not null;

	/// <summary>
	/// Creates a new completion popup with the given maximum height, closing the popup created or tracked
	/// by an earlier call.
	/// </summary>
	/// <param name="maxHeight">
	/// The maximum popup height; the popup sizes to its content up to this value. The completion presenter
	/// passes <see cref="CompletionPopupOptions.MaxHeight"/>.
	/// </param>
	/// <returns>The created popup, which becomes the tracked <see cref="ActivePopup"/> once it is shown.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="maxHeight"/> is negative or not finite.
	/// </exception>
	/// <remarks>
	/// Any tracked popup is closed by the replacement and <see cref="PopupClosed"/>
	/// is raised for it. The created popup is not tracked until it is shown through <see cref="Show"/>.
	/// The keyed look of the completion frame goes on the element that draws the frame of the engine's completion popup
	/// (<see cref="CompletionSeam.CreatePopup"/> names it). The caller sizes that element before showing the popup.
	/// </remarks>
	internal CompletionPopup Create(double maxHeight)
	{
		if (!NumericValidation.IsFiniteNonNegative(maxHeight))
			throw new ArgumentOutOfRangeException(nameof(maxHeight), maxHeight, "The maximum popup height must be finite and non-negative.");

		// A popup that was created but never shown is not tracked, so it must be closed here; otherwise, a
		// repeated Create without Show would leave the first popup untracked and never closed.
		Close();

		return _createdPopup = CompletionSeam.CreatePopup(_textArea, maxHeight);
	}

	/// <summary>
	/// Shows the completion popup created by <see cref="Create"/>, if one exists, and tracks it until it closes.
	/// </summary>
	/// <remarks>
	/// A show failure leaves the popup untracked; <see cref="Close"/> can still close it. Only the popup created
	/// by the most recent <see cref="Create"/> call is shown, and no popup can be tracked when this method runs:
	/// <see cref="Create"/> closes any popup created or tracked by an earlier call before it creates its own.
	/// </remarks>
	internal void Show()
	{
		if (_createdPopup is not CompletionPopup popup)
			return;

		TrackPopup(popup);

		try
		{
			_showPopup(popup);
			_createdPopup = null;
		}
		catch
		{
			// A failed show must not leave the popup tracked: the event would never be raised for a popup
			// that never became visible.
			UntrackPopup(popup);
			throw;
		}
	}

	/// <summary>
	/// Closes the currently tracked completion popup, or the popup that the owning <see cref="CompletionPresenter"/>
	/// created, shown or not.
	/// </summary>
	public void Close()
	{
		CompletionPopup? popup = ActivePopup ?? _createdPopup;

		if (popup is null)
			return;

		bool wasTracked = ReferenceEquals(popup, ActivePopup);

		UntrackPopup(popup);
		_createdPopup = null;
		popup.Close();

		if (wasTracked)
			PopupClosed?.Invoke(this, EventArgs.Empty);
	}

	private void TrackPopup(CompletionPopup completionPopup)
	{
		ActivePopup = completionPopup;

		_closedHandler = (sender, e) =>
		{
			UntrackPopup(completionPopup);
			PopupClosed?.Invoke(this, EventArgs.Empty);
		};

		completionPopup.Closed += _closedHandler;
	}

	private void UntrackPopup(CompletionPopup? completionPopup)
	{
		if (completionPopup is null || _closedHandler is null || !ReferenceEquals(completionPopup, ActivePopup))
			return;

		completionPopup.Closed -= _closedHandler;
		_closedHandler = null;

		ActivePopup = null;
	}
}

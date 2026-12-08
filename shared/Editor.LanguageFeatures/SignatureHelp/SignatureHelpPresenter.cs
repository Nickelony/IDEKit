using Nickelony.CodeKit.LanguageFeatures.Controllers.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
#if AVALONIA
using AvaloniaEdit.Editing;
using PopupContent = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SignatureHelp;

#else
using ICSharpCode.AvalonEdit.Editing;
using PopupContent = System.Windows.UIElement;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SignatureHelp;

#endif // AVALONIA

/// <summary>Shows a signature help answer in a popup below its request offset, with content the host builds.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="Show"/> matches <see cref="SignatureHelpControllerHooks.ShowSignatureHelp"/>, and the presenter overload
/// of <see cref="SignatureHelpControllerFactory"/> wires it to a controller.
/// </description>
/// </item>
/// <item>
/// <description>
/// The popup closes on Esc, on a press of a pointer button in the text area outside the popup, when the text area loses
/// keyboard focus, when its window deactivates, when the text area replaces its document, and when the toolkit closes it.
/// It raises <see cref="Dismissed"/> for each of those.
/// </description>
/// </item>
/// <item><description>Typed text leaves the popup open, because the call it describes goes on.</description></item>
/// <item>
/// <description>
/// A show while the window is inactive hides the popup instead, so the answer is dropped and the next trigger character
/// asks again.
/// </description>
/// </item>
/// <item>
/// <description>
/// The popup takes the text area as its logical parent where the toolkit needs one to style the content, so a code
/// block of the content renders.
/// </description>
/// </item>
/// <item>
/// <description>
/// The popup refuses keyboard focus, because it closes when the text area loses it, so a focusable element of the content,
/// such as a link, works by pointer and a press on it keeps the popup open.
/// </description>
/// </item>
/// <item>
/// <description>
/// The presenter must be created and used on the text area's thread, and the host disposes it with the editor.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class SignatureHelpPresenter : IDisposable
{
	private readonly TextArea _textArea;
	private readonly Func<SignatureHelpInformation, PopupContent?> _buildContent;

	// The controller that the factory wired to the presenter, which the latest wiring replaces, so a recreated controller does not leave the
	// disposed one reachable from the presenter.
	private SignatureHelpController? _controller;
	private Action? _caretMoved;
	private IDisposable? _typedText;

	/// <param name="textArea">The text area whose signature help the popup shows.</param>
	/// <param name="buildContent">
	/// Builds the content for an answer, such as the active signature rendered as Markdown;
	/// it returns <see langword="null"/> to show nothing, which hides the popup. It runs on the text area's thread.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/> or <paramref name="buildContent"/> is <see langword="null"/>.
	/// </exception>
	public SignatureHelpPresenter(TextArea textArea, Func<SignatureHelpInformation, PopupContent?> buildContent)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(buildContent);

		_textArea = textArea;
		_buildContent = buildContent;

		Popup = new FeaturePopupPresenter(textArea, FeaturePopupDismissalKinds.PointerPress);
		Popup.Dismissed += HandlePopupDismissed;

		textArea.Caret.PositionChanged += HandleCaretPositionChanged;
	}

	/// <summary>
	/// Raised on the text area's thread when the popup closed on its own, such as on Esc or on a document replacement.
	/// </summary>
	/// <remarks>
	/// The closes are Esc, a press of a pointer button in the text area, the focus loss of the text area, the deactivation of its window, a document replacement,
	/// and the toolkit closing the popup. <see cref="Hide"/> and a show that hides the popup raise nothing, so a host
	/// that hides the popup itself hears only the closes it did not make. A controller that the factory wired
	/// to the presenter is dismissed on each of these closes before the event is raised.
	/// </remarks>
	public event EventHandler? Dismissed;

	/// <summary>Whether the signature help popup is open.</summary>
	public bool IsOpen => Popup.IsOpen;

	/// <summary>The shared popup, which a test reads.</summary>
	internal FeaturePopupPresenter Popup { get; }

	/// <summary>
	/// Shows an answer below a document offset, or hides the popup when the content builder
	/// returns <see langword="null"/>.
	/// </summary>
	/// <param name="information">The answer to show.</param>
	/// <param name="offset">
	/// The document offset to anchor at, which a controller passes as the offset of its request.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="information"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The content is built only for a show that can succeed, so a show while the window is inactive or after disposal
	/// calls no builder.
	/// </remarks>
	public void Show(SignatureHelpInformation information, int offset)
	{
		ArgumentNullException.ThrowIfNull(information);

		if (!Popup.CanShow() || _buildContent(information) is not { } content)
		{
			Popup.Hide();
			return;
		}

		Popup.Show(content, offset);
	}

	/// <summary>
	/// Closes the popup without raising <see cref="Dismissed"/>; a call while it is closed does nothing.
	/// </summary>
	/// <remarks>
	/// A controller that the factory wired to the presenter is dismissed first, so it never counts a popup visible
	/// that the host closed.
	/// </remarks>
	public void Hide()
	{
		_controller?.Dismiss();
		Popup.Hide();
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_textArea.Caret.PositionChanged -= HandleCaretPositionChanged;
		Popup.Dismissed -= HandlePopupDismissed;

		_controller = null;
		_caretMoved = null;

		_typedText?.Dispose();
		_typedText = null;
		Popup.Dispose();
	}

	/// <summary>
	/// Wires the controller the factory created, replacing an earlier wiring, so the presenter's closes and caret moves
	/// reach it.
	/// </summary>
	/// <param name="controller">The controller, which a close of the popup or <see cref="Hide"/> dismisses.</param>
	/// <param name="caretMoved">Invoked when the caret moves while the popup is open.</param>
	/// <param name="typedText">
	/// The subscription that starts the controller's requests on typed characters, which the presenter disposes
	/// when a later wiring replaces it or the presenter is disposed, or <see langword="null"/> for none.
	/// </param>
	internal void Attach(SignatureHelpController controller, Action caretMoved, IDisposable? typedText)
	{
		_typedText?.Dispose();

		_controller = controller;
		_caretMoved = caretMoved;
		_typedText = typedText;
	}

	/// <summary>
	/// Closes the popup for the controller's own dismissal, which must not dismiss the controller again.
	/// </summary>
	internal void HideForController() => Popup.Hide();

	private void HandleCaretPositionChanged(object? sender, EventArgs e)
	{
		if (Popup.IsOpen)
			_caretMoved?.Invoke();
	}

	private void HandlePopupDismissed(object? sender, EventArgs e)
	{
		_controller?.Dismiss();
		Dismissed?.Invoke(this, EventArgs.Empty);
	}
}

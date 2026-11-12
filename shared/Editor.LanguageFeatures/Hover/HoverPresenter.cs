using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIAEDIT
using Avalonia;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Popups;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using PopupContent = Avalonia.Controls.Control;
#else
using System.Windows;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Popups;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using PopupContent = System.Windows.UIElement;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

#endif

/// <summary>Shows the hover and the diagnostic under the pointer in a popup below their text, with content the host builds.</summary>
/// <remarks>
/// <para>
/// <see cref="Show"/> matches <see cref="HoverControllerHooks.ShowHover"/>, so a host passes it as the hook. The popup anchors
/// at the start of the hover's range, else of the diagnostic's range, else at the offset the controller targets. It closes on any change
/// of the document's text, typed, deleted, pasted or applied from another view, when the text area replaces its document, on Esc, when the text area
/// loses keyboard focus and when its window deactivates, and a show while the window is inactive hides it instead.
/// </para>
/// <para>
/// The popup takes the text area as its logical parent where the toolkit needs one to style the content, so a code block of the content renders.
/// The presenter must be created and used on the text area's thread, and the host disposes it with the editor.
/// </para>
/// <para>
/// <see cref="HoverPresentationOptions.KeepOpenOverPopup"/> lets the pointer move onto the popup,
/// and <see cref="HoverPresentationOptions.AnchorAtPointer"/> opens the popup under the pointer.
/// </para>
/// </remarks>
public sealed class HoverPresenter : IDisposable
{
	// A hide waits this long for the pointer to reach the popup, which a pointer crossing from the hovered text onto the popup needs.
	private static readonly TimeSpan s_hideGrace = TimeSpan.FromMilliseconds(250);

	private readonly Func<HoverInformation?, Diagnostic?, PopupContent?> _buildContent;
	private readonly TextArea _textArea;
	private readonly DispatcherDebouncer? _graceHide;
	private readonly IDisposable? _pointerSubscription;

	private FeaturePopupTheme _theme;

	// The latest pointer position over the text area, which an anchor at the pointer reads.
	private Point? _pointer;

	/// <param name="textArea">The text area whose hovers the popup shows.</param>
	/// <param name="buildContent">
	/// Builds the content for a hover, a diagnostic or both, such as rendered Markdown; it returns <see langword="null"/>
	/// to show nothing, which hides the popup. It is never called with both arguments <see langword="null"/>.
	/// </param>
	/// <param name="presentation">The popup theme, or <see langword="null"/> for <see cref="HoverPresentationOptions.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> or <paramref name="buildContent"/> is <see langword="null"/>.</exception>
	public HoverPresenter(
		TextArea textArea,
		Func<HoverInformation?, Diagnostic?, PopupContent?> buildContent,
		HoverPresentationOptions? presentation = null
	)
		: this(
			textArea: textArea ?? throw new ArgumentNullException(nameof(textArea)),
			buildContent: buildContent ?? throw new ArgumentNullException(nameof(buildContent)),
			presentation,
			readsPointerOverPopup: null
		) { }

	/// <param name="textArea">The text area whose hovers the popup shows.</param>
	/// <param name="buildContent">Builds the content for a hover, a diagnostic or both.</param>
	/// <param name="presentation">The popup theme, or <see langword="null"/> for the defaults.</param>
	/// <param name="readsPointerOverPopup">
	/// Replaces the engine's answer to whether the pointer is over the popup, or <see langword="null"/> to ask the engine.
	/// </param>
	internal HoverPresenter(
		TextArea textArea,
		Func<HoverInformation?, Diagnostic?, PopupContent?> buildContent,
		HoverPresentationOptions? presentation,
		Func<bool>? readsPointerOverPopup
	)
	{
		presentation ??= HoverPresentationOptions.Default;

		_buildContent = buildContent;
		_textArea = textArea;

		Popup = new FeaturePopupPresenter(textArea, closesOnTextChange: true, readsPointerOverPopup);
		_theme = presentation.Theme;

		if (presentation.KeepOpenOverPopup)
		{
			_graceHide = new DispatcherDebouncer(s_hideGrace, UiDispatcher.From(textArea.Dispatcher));
			Popup.PointerOverChanged += HandlePopupPointerOverChanged;
		}

		if (presentation.AnchorAtPointer)
			_pointerSubscription = HoverSeam.SubscribePointer(textArea, moved: position => _pointer = position, left: () => _pointer = null);

		ApplyTheme();
	}

	/// <summary>
	/// The frame of the popup; it starts as <see cref="HoverPresentationOptions.Theme"/>, and an assignment restyles an open popup at once.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public FeaturePopupTheme Theme
	{
		get => _theme;
		set
		{
			_theme = value ?? throw new ArgumentNullException(nameof(value));
			ApplyTheme();
		}
	}

	public bool IsOpen => Popup.IsOpen;

	/// <summary>The shared popup, which a test reads.</summary>
	internal FeaturePopupPresenter Popup { get; }

	/// <summary>Shows the hover and the diagnostic, or hides the popup when both are <see langword="null"/>.</summary>
	/// <param name="information">The hover content, or <see langword="null"/> when there is none.</param>
	/// <param name="diagnostic">The diagnostic under the pointer, or <see langword="null"/> when there is none.</param>
	/// <param name="offset">
	/// The document offset to anchor at when neither argument carries a range, or <see langword="null"/> when the evaluation found no target.
	/// </param>
	/// <remarks>
	/// The content is built only for a show that can succeed, so a show while the window is inactive or after disposal calls no builder.
	/// </remarks>
	public void Show(HoverInformation? information, Diagnostic? diagnostic, int? offset)
	{
		// A pointer over the popup keeps it as it is, because the text under the popup is not what the pointer addresses.
		if (_graceHide is not null && Popup.IsOpen && Popup.IsPointerOver)
			return;

		int? anchorOffset = information?.Range?.Offset ?? diagnostic?.Range.Offset ?? offset;

		if (!Popup.CanShow())
		{
			Hide();
			return;
		}

		if ((information is null && diagnostic is null) || anchorOffset is not { } anchor)
		{
			HideAfterGrace();
			return;
		}

		if (_buildContent(information, diagnostic) is not { } content)
		{
			HideAfterGrace();
			return;
		}

		_graceHide?.Cancel();

		if (_pointer is { } pointer)
			Popup.Show(content, pointer);
		else
			Popup.Show(content, anchor);
	}

	/// <summary>Closes the popup; a call while it is closed does nothing.</summary>
	public void Hide()
	{
		_graceHide?.Cancel();
		Popup.Hide();
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_graceHide?.Dispose();
		_pointerSubscription?.Dispose();
		Popup.Dispose();
	}

	// A hide that the controller asks for while the pointer crosses to the popup waits for the pointer, and closes the popup when it never arrives.
	private void HideAfterGrace()
	{
		if (_graceHide is null || !Popup.IsOpen)
		{
			Hide();
			return;
		}

		_graceHide.Arm(() =>
		{
			if (!Popup.IsPointerOver)
				Hide();
		});
	}

	// A pointer that left the popup for the text lets the next hover decision settle the popup; a pointer that left both closes it after the grace.
	private void HandlePopupPointerOverChanged(object? sender, EventArgs e)
	{
		if (Popup.IsPointerOver)
		{
			_graceHide?.Cancel();
			return;
		}

		_graceHide?.Arm(() =>
		{
			if (!Popup.IsPointerOver && !IsPointerOverTextArea())
				Hide();
		});
	}

	private bool IsPointerOverTextArea() =>
#if AVALONIAEDIT
		_textArea.IsPointerOver;
#else
		_textArea.IsMouseOver;
#endif // AVALONIAEDIT

	private void ApplyTheme()
	{
		Popup.ApplyTheme(
			background: _theme.Background,
			borderBrush: _theme.BorderBrush,
			borderThickness: _theme.BorderThickness,
			cornerRadius: _theme.CornerRadius,
			padding: _theme.Padding,
			maxWidth: _theme.MaxWidth
		);
	}
}

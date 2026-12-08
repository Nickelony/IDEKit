using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using PopupContent = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

#else
using System.Windows;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using PopupContent = System.Windows.UIElement;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

#endif // AVALONIA

/// <summary>
/// Shows the hover and the diagnostic under the pointer in a popup below their text, with content the host builds.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="Show"/> matches <see cref="HoverControllerHooks.ShowHover"/>, so a host passes it as the hook.
/// </description>
/// </item>
/// <item>
/// <description>
/// The popup anchors at the start of the hover's range, else of the diagnostic's range, else at the offset
/// the controller targets.
/// </description>
/// </item>
/// <item>
/// <description>
/// The popup closes on any change of the document's text, typed, deleted, pasted or applied
/// from another view, on a move of the caret after it opened, on a scroll of the view, on a press of a pointer button
/// in the text area outside the popup, when the text area replaces its document, on Esc, when the text area loses keyboard
/// focus, and when its window deactivates. A show while the window is inactive hides it instead.
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesPopupDismissalGuide.md">The dismissal guide</see>
/// compares each rule with Visual Studio Code.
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
/// The popup never takes the keyboard focus, because it closes when the text area loses it. A focusable element of the
/// content, such as a link, therefore works by pointer, and a press on it keeps the popup open.
/// </description>
/// </item>
/// <item>
/// <description>
/// The presenter must be created and used on the text area's thread, and the host disposes it with the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="HoverPresentationOptions.KeepOpenOverPopup"/> lets the pointer move onto the popup,
/// and <see cref="HoverPresentationOptions.AnchorAtPointer"/> opens the popup under the pointer.
/// </description>
/// </item>
/// <item>
/// <description>
/// With <see cref="HoverQuickFixHooks"/>, the popup of a diagnostic asks the host
/// after it showed the popup whether the diagnostic has quick fixes, and adds a row below the content that opens
/// them when it has. The row opens the same code action menu as the light bulb, listing the quick fixes of the
/// diagnostic, where the popup was. A popup without a diagnostic shows no row. A hook that throws is contained and
/// logged as a warning through the logger of the presenter: no row shows for a fault of the question, and a fault
/// of the opening leaves the popup closed.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class HoverPresenter : IDisposable
{
	[LoggerMessage(
		EventId = 1013,
		EventName = "HoverQuickFixLookupFailed",
		Level = LogLevel.Warning,
		Message = "The host failed to say whether a diagnostic has quick fixes, so the hover shows no row for them."
	)]
	private static partial void LogQuickFixLookupFailed(ILogger logger, Exception exception);

	[LoggerMessage(
		EventId = 1014,
		EventName = "HoverQuickFixOpenFailed",
		Level = LogLevel.Warning,
		Message = "The host failed to open the quick fixes of a diagnostic."
	)]
	private static partial void LogQuickFixOpenFailed(ILogger logger, Exception exception);

	// A hide waits this long for the pointer to reach the popup, which a pointer crossing from the hovered text onto the popup needs. The delay is
	// the default of the hiding delay of the hover in Visual Studio Code.
	private static readonly TimeSpan s_hideGrace = TimeSpan.FromMilliseconds(300);

	private readonly Func<HoverInformation?, Diagnostic?, PopupContent?> _buildContent;
	private readonly TextArea _textArea;
	private readonly HoverQuickFixHooks? _quickFixHooks;
	private readonly ILogger _logger;
	private readonly string _quickFixLabel;
	private readonly DispatcherDebouncer? _graceHide;
	private readonly IDisposable? _pointerSubscription;

	// The request of the quick fixes of the diagnostic that the popup shows, which the next show, a hide and a close supersede.
	private CancellationTokenSource? _quickFixRequest;

	// The latest pointer position over the text area, which an anchor at the pointer reads.
	private Point? _pointer;

	private bool _isDisposed;

	/// <param name="textArea">The text area whose hovers the popup shows.</param>
	/// <param name="buildContent">
	/// Builds the content for a hover, a diagnostic or both, such as rendered Markdown;
	/// it returns <see langword="null"/> to show nothing, which hides the popup. It is never called
	/// with both arguments <see langword="null"/>, and it runs on the text area's thread.
	/// </param>
	/// <param name="presentation">
	/// The presentation, or <see langword="null"/> for <see cref="HoverPresentationOptions.Default"/>.
	/// </param>
	/// <param name="quickFixHooks">
	/// The hooks that add the row of the quick fixes to the popup of a diagnostic,
	/// or <see langword="null"/> for a popup that shows none.
	/// </param>
	/// <param name="logger">An optional logger for a fault of a quick-fix hook, which the presenter contains.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/> or <paramref name="buildContent"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// A hook of <paramref name="quickFixHooks"/> is <see langword="null"/>.
	/// </exception>
	public HoverPresenter(
		TextArea textArea,
		Func<HoverInformation?, Diagnostic?, PopupContent?> buildContent,
		HoverPresentationOptions? presentation = null,
		HoverQuickFixHooks? quickFixHooks = null,
		ILogger? logger = null
	)
		: this(
			textArea: textArea ?? throw new ArgumentNullException(nameof(textArea)),
			buildContent: buildContent ?? throw new ArgumentNullException(nameof(buildContent)),
			presentation,
			quickFixHooks,
			readsPointerOverPopup: null,
			logger
		) { }

	/// <param name="textArea">The text area whose hovers the popup shows.</param>
	/// <param name="buildContent">
	/// Builds the content for a hover, a diagnostic or both; it runs on the text area's thread.
	/// </param>
	/// <param name="presentation">The presentation, or <see langword="null"/> for the defaults.</param>
	/// <param name="quickFixHooks">The hooks of the quick-fix row, or <see langword="null"/> for none.</param>
	/// <param name="readsPointerOverPopup">
	/// Replaces the engine's answer to whether the pointer is over the popup, or <see langword="null"/> to ask
	/// the engine.
	/// </param>
	/// <param name="logger">An optional logger for a fault of a quick-fix hook.</param>
	internal HoverPresenter(
		TextArea textArea,
		Func<HoverInformation?, Diagnostic?, PopupContent?> buildContent,
		HoverPresentationOptions? presentation,
		HoverQuickFixHooks? quickFixHooks,
		Func<bool>? readsPointerOverPopup,
		ILogger? logger = null
	)
	{
		presentation ??= HoverPresentationOptions.Default;

		if (quickFixHooks is { HasQuickFixesAsync: null } or { TryOpenQuickFixes: null })
			throw new ArgumentException("A hook of the quick fixes is null.", nameof(quickFixHooks));

		_buildContent = buildContent;
		_textArea = textArea;
		_quickFixHooks = quickFixHooks;
		_logger = logger ?? NullLogger.Instance;
		_quickFixLabel = presentation.QuickFixLabel;

		Popup = new FeaturePopupPresenter(
			textArea,
			dismissedBy: FeaturePopupDismissalKinds.TextChange | FeaturePopupDismissalKinds.CaretMove | FeaturePopupDismissalKinds.Scroll | FeaturePopupDismissalKinds.PointerPress,
			readsPointerOverPopup
		);

		// A popup that closes on its own, such as on an edit, leaves no content for the answer of a request to join.
		Popup.Dismissed += (_, _) => CancelQuickFixRequest();

		if (presentation.KeepOpenOverPopup)
		{
			_graceHide = new DispatcherDebouncer(s_hideGrace, UiDispatcher.From(textArea.Dispatcher));
			Popup.PointerOverChanged += HandlePopupPointerOverChanged;
		}

		if (presentation.AnchorAtPointer)
			_pointerSubscription = HoverSeam.SubscribePointer(textArea, moved: (position, _) => _pointer = position, left: () => _pointer = null);
	}

	/// <summary>Whether the hover popup is open.</summary>
	public bool IsOpen => Popup.IsOpen;

	/// <summary>The shared popup, which a test reads.</summary>
	internal FeaturePopupPresenter Popup { get; }

	/// <summary>Shows the hover and the diagnostic, or hides the popup when both are <see langword="null"/>.</summary>
	/// <param name="information">The hover content, or <see langword="null"/> when there is none.</param>
	/// <param name="diagnostic">The diagnostic under the pointer, or <see langword="null"/> when there is none.</param>
	/// <param name="offset">
	/// The document offset to anchor at when neither argument carries a range,
	/// or <see langword="null"/> when the evaluation found no target.
	/// </param>
	/// <remarks>
	/// The content is built only for a show that can succeed, so a show while the window is inactive or after disposal
	/// calls no builder.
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
		CancelQuickFixRequest();

		PopupContent shown = content;
		PopupContent? panel = null;

		if (_quickFixHooks is not null && diagnostic is not null)
			shown = panel = HoverSeam.CreateQuickFixPanel(content);

		bool isShown = _pointer is { } pointer ? Popup.Show(shown, pointer) : Popup.Show(shown, anchor);

		// The request starts after the popup showed, so the hover never waits for the host.
		if (isShown && panel is not null && diagnostic is not null && _quickFixHooks is { } hooks)
			_ = AddQuickFixLinkAsync(hooks, diagnostic, panel);
	}

	/// <summary>Closes the popup; a call while it is closed does nothing.</summary>
	public void Hide()
	{
		_graceHide?.Cancel();
		CancelQuickFixRequest();
		Popup.Hide();
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_isDisposed = true;

		_graceHide?.Dispose();
		_pointerSubscription?.Dispose();

		CancelQuickFixRequest();
		Popup.Dispose();
	}

	// The row joins the popup when the host answers that the diagnostic has quick fixes and the popup still shows the content that asked.
	private async Task AddQuickFixLinkAsync(HoverQuickFixHooks hooks, Diagnostic diagnostic, PopupContent panel)
	{
		var request = new CancellationTokenSource();

		_quickFixRequest = request;
		CancellationToken token = request.Token;

		try
		{
			if (!await hooks.HasQuickFixesAsync(diagnostic, token).ConfigureAwait(true))
				return;

			// The answer can complete on any thread, and the popup belongs to the thread of the text area.
			await UiDispatcher
				.From(_textArea.Dispatcher)
				.InvokeAsync(() =>
				{
					if (!token.IsCancellationRequested && Popup.IsOpen)
					{
						HoverSeam.AddQuickFixLink(
							panel,
							textArea: _textArea,
							label: _quickFixLabel,
							invoked: () => OpenQuickFixes(hooks, diagnostic)
						);
					}
				})
				.ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested) { }
		catch (Exception exception)
		{
			// A host that fails to answer shows no row, and the fault is logged because nothing else observes this task.
			LogQuickFixLookupFailed(_logger, exception);
		}
	}

	// The quick fixes replace the popup: the diagnostic and the place of the popup are read first, the popup closes, and the host opens its menu once
	// the input that activated the row has ended, so the menu does not open while the closing popup still holds the pointer.
	private void OpenQuickFixes(HoverQuickFixHooks hooks, Diagnostic diagnostic)
	{
		if (Popup.Origin is not { } origin)
			return;

		Hide();

		UiDispatcher.From(_textArea.Dispatcher).Post(() => RunOpenQuickFixes(hooks, diagnostic, origin), UiDispatcherPriority.Background);
	}

	private void RunOpenQuickFixes(HoverQuickFixHooks hooks, Diagnostic diagnostic, Point origin)
	{
		if (_isDisposed)
			return;

		// The popup is closed before the call and the presenter does not act on the answer, so a fault is all that is left to report.
		CallbackContainment.TryRun(() => hooks.TryOpenQuickFixes(diagnostic, origin), exception => LogQuickFixOpenFailed(_logger, exception), out _);
	}

	private void CancelQuickFixRequest()
	{
		_quickFixRequest?.Cancel();
		_quickFixRequest = null;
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
#if AVALONIA
		_textArea.IsPointerOver;
#else
		_textArea.IsMouseOver;
#endif // AVALONIA
}

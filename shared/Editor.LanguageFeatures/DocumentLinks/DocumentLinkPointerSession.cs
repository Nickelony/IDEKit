using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
#if AVALONIAEDIT
using Avalonia;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;
using PointerModifiers = Avalonia.Input.KeyModifiers;
#else
using System.Windows;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Navigation;
using PointerModifiers = System.Windows.Input.ModifierKeys;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;

#endif

/// <summary>Opens the link under each left click that holds the opening modifiers, from attachment until disposal.</summary>
/// <remarks>
/// <para>
/// The press is claimed in the routed handler, before anything awaits, so the editor's own press handler never sees it. A press that holds
/// the modifiers over text that no link covers is not claimed, so another gesture of the text area, such as the definition navigation
/// of a Ctrl+click, still takes it.
/// </para>
/// <para>
/// A press over a link is registered as a claim of the text area, so the definition navigation leaves it whichever of the two attached first.
/// </para>
/// <para>
/// One opening is in flight at a time: a later click on a link cancels the earlier one, and disposal cancels the one in flight. Every member runs
/// on the text area's thread, where the presses arrive.
/// </para>
/// </remarks>
internal sealed partial class DocumentLinkPointerSession : IDisposable
{
	[LoggerMessage(EventId = 1112, EventName = "DocumentLinkOpenFailed", Level = LogLevel.Warning, Message = "Opening the document link of a pointer click failed.")]
	private static partial void LogOpenFailed(ILogger logger, Exception exception);

	private readonly DocumentLinkColorizer _colorizer;
	private readonly DocumentLinkController _controller;
	private readonly PointerModifiers _modifiers;
	private readonly Func<Point, int?> _textOffsetFromPoint;
	private readonly ILogger _logger;

	private readonly IDisposable _subscription;
	private readonly IDisposable _claim;

	// The cancellation of the opening in flight, or null when none is; a later click or the disposal cancels it.
	private CancellationTokenSource? _opening;

	/// <param name="textArea">The text area whose clicks open links.</param>
	/// <param name="colorizer">Finds the link under the click.</param>
	/// <param name="controller">Opens the link.</param>
	/// <param name="modifiers">The modifier keys an opening click holds, and no others.</param>
	/// <param name="textOffsetFromPoint">
	/// Maps a point in the text area to the offset of the text under it, or to <see langword="null"/> off the text;
	/// <see langword="null"/> selects <see cref="TextAreaExtensions.TryGetTextOffsetFromPoint"/>. A test replaces it instead of placing a real
	/// pointer over rendered text.
	/// </param>
	/// <param name="heldModifiers">
	/// Reads the modifier keys a press holds in place of the input, or <see langword="null"/> to read them from the input.
	/// A test replaces it, because it cannot hold a key of the real keyboard.
	/// </param>
	/// <param name="logger">The logger that receives a failed opening, or <see langword="null"/>.</param>
	internal DocumentLinkPointerSession(
		TextArea textArea,
		DocumentLinkColorizer colorizer,
		DocumentLinkController controller,
		PointerModifiers modifiers,
		Func<Point, int?>? textOffsetFromPoint = null,
		Func<PointerModifiers>? heldModifiers = null,
		ILogger? logger = null
	)
	{
		_colorizer = colorizer;
		_controller = controller;
		_modifiers = modifiers;
		_textOffsetFromPoint = textOffsetFromPoint ?? (point => textArea.TryGetTextOffsetFromPoint(point, out int offset) ? offset : null);
		_logger = logger ?? NullLogger.Instance;
		_subscription = PointerNavigationSeam.SubscribePress(textArea, HandlePress, heldModifiers);
		_claim = PointerPressGate.Add(textArea, (offset, held) => held == _modifiers && _colorizer.FindAt(offset) is not null);
	}

	/// <summary>The task of the latest opening, which completes after the host answered; a test awaits it.</summary>
	internal Task CurrentOpening { get; private set; } = Task.CompletedTask;

	public void Dispose()
	{
		_claim.Dispose();
		_subscription.Dispose();

		_opening?.Cancel();
	}

	// Claims a press that holds the modifiers over a link and starts its opening, which supersedes the one in flight.
	private bool HandlePress(Point position, PointerModifiers modifiers)
	{
		if (modifiers != _modifiers || _textOffsetFromPoint(position) is not { } offset || _colorizer.FindAt(offset) is not { } link)
			return false;

		_opening?.Cancel();

		var opening = new CancellationTokenSource();
		_opening = opening;

		CurrentOpening = OpenAsync(link, opening);
		return true;
	}

	private async Task OpenAsync(DocumentLink link, CancellationTokenSource opening)
	{
		try
		{
			await _controller.OpenAsync(link, opening.Token).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (opening.IsCancellationRequested) { }
		catch (Exception exception)
		{
			// The click has no caller to report to, so a failed provider or host callback is logged.
			LogOpenFailed(_logger, exception);
		}
		finally
		{
			if (ReferenceEquals(_opening, opening))
				_opening = null;

			opening.Dispose();
		}
	}
}

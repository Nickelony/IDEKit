using Microsoft.Extensions.Logging;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

public sealed partial class CompletionPresenter
{
	private CompletionTooltipPresenter? _tooltipPresenter;

	/// <summary>Indicates whether a debounced tooltip update is waiting for its delay.</summary>
	internal bool IsTooltipUpdatePending => _tooltipPresenter?.IsUpdatePending ?? false;

	/// <summary>Cancels any pending completion tooltip update.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the presenter's dispatcher thread.</exception>
	public void CancelTooltipUpdate()
	{
		if (_isDisposed)
			return;

		_dispatcher.VerifyAccess();

		CancelTooltipUpdateCore();
	}

	// The presenter creates its resolve debouncer on construction and arms it on the first selection,
	// so debounced description updates work even when the host schedules no requests.
	private partial void InitializeTooltip(CompletionPresentationOptions presentation, CompletionPresenterHooks? hooks, ILogger logger)
	{
		_tooltipPresenter = new CompletionTooltipPresenter(
			context: new CompletionTooltipPresenterContext(
				Dispatcher: _dispatcher,
				GetActiveWindow: () => WindowPresenter.ActiveWindow,
				SetTooltipState
			),

			placement: presentation.TooltipPlacement,
			horizontalOffset: presentation.TooltipHorizontalOffset,
			hooks,
			resolveDelay: presentation.TooltipResolveDelay,
			logger
		);
	}

	private partial void AttachTooltip(CompletionPopup completionWindow) => _tooltipPresenter?.Attach(completionWindow);

	private static partial void CloseTooltip(CompletionPopup completionWindow) => completionWindow.Tooltip.IsOpen = false;

	private partial void CancelTooltipUpdateCore() => _tooltipPresenter?.CancelUpdate();

	private partial void DetachTooltip() => _tooltipPresenter?.Detach();

	private partial void DisposeTooltip() => _tooltipPresenter?.Dispose();
}

using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

/// <summary>Groups the accessors the tooltip presenter reads from its owning completion presenter.</summary>
/// <param name="Dispatcher">The editor dispatcher the tooltip pipeline runs on.</param>
/// <param name="GetActiveWindow">The accessor for the currently tracked completion popup, or <see langword="null"/> when none is tracked.</param>
/// <param name="SetTooltipState">The callback that reports tooltip visibility and content to the completion presentation state.</param>
internal sealed record CompletionTooltipPresenterContext(
	IUiDispatcher Dispatcher,
	Func<CompletionPopup?> GetActiveWindow,
	Action<object?, bool> SetTooltipState
);

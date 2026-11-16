using Avalonia.Controls;
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Provides the Avalonia half of the completion tooltip helpers that the shared completion tests call.
/// </summary>
internal static class CompletionTooltipTestHelpers
{
	/// <summary>Creates hooks that resolve each selected item's description to a fixed text.</summary>
	/// <param name="onResolve">The action that runs for each description resolution.</param>
	/// <returns>The hooks.</returns>
	internal static CompletionPresenterHooks CreateCountingHooks(Action onResolve)
	{
		return new()
		{
			ResolveDescriptionAsync = (_, _) =>
			{
				onResolve();
				return Task.FromResult<object?>("resolved description");
			},
		};
	}

	/// <summary>
	/// Creates the hooks that the wiring smoke tests pass: the editor's font, the item text, and the item's
	/// own description.
	/// </summary>
	/// <param name="editor">The editor whose font reaches the completion list.</param>
	/// <returns>The hooks.</returns>
	/// <remarks>
	/// The popup carries no font of its own, so the editor's font is applied to the completion list.
	/// </remarks>
	internal static CompletionPresenterHooks CreateWiringHooks(TextEditor editor)
	{
		return new()
		{
			ConfigurePopup = window => CompletionPresenterTestHelpers.SetFontSize(window, editor.FontSize),
			GetDisplayInfo = item => (item.Text, null),
			ResolveDescriptionAsync = (item, _) => Task.FromResult<object?>(item.Description),
		};
	}

	/// <summary>Cancels the tooltip update that the presenter scheduled.</summary>
	/// <param name="completion">The completion presenter.</param>
	internal static void CancelPendingUpdate(CompletionPresenter completion) => completion.CancelTooltipUpdate();

	/// <summary>Opens the tooltip of the window with content that describes an earlier selection.</summary>
	/// <param name="window">The completion popup.</param>
	/// <returns>An action that asserts the stale content is gone.</returns>
	/// <remarks>
	/// The selection of the refreshed list can reopen the tooltip, so the invariant is that the stale content is gone,
	/// not that nothing is open.
	/// </remarks>
	internal static Action ArmStaleTooltip(CompletionPopup window)
	{
		ToolTip tooltip = window.Tooltip;

		var staleContent = new TextBlock { Text = "old tooltip" };

		tooltip.Content = staleContent;
		window.IsTooltipOpen = true;

		return () =>
			Assert.IsFalse(
				window.IsTooltipOpen && ReferenceEquals(staleContent, tooltip.Content),
				"The stale tooltip of the previous selection survived the refresh."
			);
	}
}

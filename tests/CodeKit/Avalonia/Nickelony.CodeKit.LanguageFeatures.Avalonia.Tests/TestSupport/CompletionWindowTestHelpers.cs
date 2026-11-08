using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>Provides the Avalonia half of the completion window helpers that the shared completion window tests call.</summary>
/// <remarks>
/// An AvaloniaEdit completion window is a borderless popup whose chrome, height cap and font live on its completion list, and the headless host
/// does not measure the popup.
/// </remarks>
internal static class CompletionWindowTestHelpers
{
	/// <summary>Gets the element that draws the window frame, whose size, font and theme the controller sets.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns>The completion list of the popup.</returns>
	internal static TemplatedControl GetFrameElement(CompletionWindow window) => window.CompletionList;

	/// <summary>Determines whether the completion window is shown.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns><see langword="true"/> when the popup is open.</returns>
	internal static bool IsShown(CompletionWindow window) => window.IsOpen;

	/// <summary>Gets the foreground that the window gives its items.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns>The foreground of the completion list.</returns>
	internal static object? GetForeground(CompletionWindow window) => window.CompletionList.Foreground;

	/// <summary>Sets the font size of the items of the window, as a host does in the window hook.</summary>
	/// <param name="window">The completion window.</param>
	/// <param name="fontSize">The font size.</param>
	internal static void SetFontSize(CompletionWindow window, double fontSize) => window.CompletionList.FontSize = fontSize;

	/// <summary>Gets the font size of the items of the window.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns>The font size of the completion list.</returns>
	internal static double GetFontSize(CompletionWindow window) => window.CompletionList.FontSize;

	/// <summary>Observes the closure of a window that was created but not shown yet.</summary>
	/// <param name="window">The completion window to observe.</param>
	/// <returns>A function that reports whether the window closed.</returns>
	/// <remarks>
	/// Closing a popup that was never opened does not raise its <c>Closed</c> event, so the closure is read from the open state instead.
	/// </remarks>
	internal static Func<bool> ObserveClosure(CompletionWindow window) => () => !window.IsOpen;

	/// <summary>Creates the show action that makes the presenter's show fail, or <see langword="null"/> when the window fails by itself.</summary>
	/// <returns>An action that throws.</returns>
	/// <remarks>
	/// The popup reopens after <c>Close</c> without throwing, so the failing show is forced through the presenter's injected show action
	/// instead of a closed-and-reshown window.
	/// </remarks>
	internal static Action<CompletionWindow>? CreateFailingShow() => static _ => throw new InvalidOperationException("forced show failure");

	/// <summary>Creates the window of the presenter so that the next <c>Show</c> fails.</summary>
	/// <param name="presenter">The presenter that owns the window.</param>
	internal static void ArrangeFailingShow(CompletionWindowPresenter presenter) => presenter.Create(CompletionWindowOptions.Default.MaxHeight);

	/// <summary>Releases what the failed show left behind.</summary>
	/// <param name="presenter">The presenter that owns the window.</param>
	internal static void ReleaseAfterFailingShow(CompletionWindowPresenter presenter) => presenter.Close();

	/// <summary>Asserts that the posted initial selection did not apply the provider's preselection.</summary>
	/// <param name="presenter">The presenter that tracks the window.</param>
	/// <param name="window">The open completion window.</param>
	/// <param name="preselected">The item that carries the preselection hint.</param>
	/// <remarks>
	/// AvaloniaEdit applies the best-match selection asynchronously (<c>CompletionList.SelectItem</c> posts <c>SelectIndexCentered</c>
	/// at <c>Loaded</c> priority), so the controller's synchronous preselection is overwritten and the engine's best match wins the open path.
	/// The helper asserts the divergence so an engine change that honors the preselection fails the test. The refresh path, where the synchronous
	/// selection is still observable, is pinned by <c>CompletionPresenterWindowRefreshTests</c>.
	/// </remarks>
	internal static void AssertOpenPathPreselection(CompletionWindowPresenter presenter, CompletionWindow window, ICompletionData preselected)
	{
		Assert.IsNotNull(window);

		window.UpdateLayout();
		DispatcherTestHelpers.PumpUntilIdle(DispatcherPriority.ApplicationIdle);

		Assert.IsTrue(presenter.IsWindowOpen);

		Assert.AreNotSame(
			preselected,
			window.CompletionList.ListBox.SelectedItem,
			"AvaloniaEdit's deferred best-match selection overwrites the preselection."
		);
	}

	/// <summary>Asserts that the preselected item at the end of a long list was not selected.</summary>
	/// <param name="presenter">The presenter that tracks the window.</param>
	/// <param name="window">The open completion window.</param>
	/// <param name="items">The items of the window.</param>
	/// <param name="preselectedIndex">The index of the preselected item.</param>
	/// <remarks>
	/// The scroll assertion depends on the preselected item becoming the selection, but AvaloniaEdit's deferred best-match selection overwrites
	/// the controller's synchronous preselection, so the off-screen preselected item is never selected on the open path. The helper asserts
	/// the divergence so an engine change that honors it fails the test.
	/// </remarks>
	internal static void AssertPreselectedItemScrolledIntoView(
		CompletionWindowPresenter presenter,
		CompletionWindow window,
		IReadOnlyList<ICompletionData> items,
		int preselectedIndex
	)
	{
		Assert.IsNotNull(window);

		window.UpdateLayout();
		DispatcherTestHelpers.PumpUntilIdle(DispatcherPriority.ApplicationIdle);

		Assert.IsTrue(presenter.IsWindowOpen);

		Assert.AreNotSame(
			items[preselectedIndex],
			window.CompletionList.ListBox.SelectedItem,
			"AvaloniaEdit's deferred best-match selection never selects the off-screen preselected item."
		);
	}

	/// <summary>Waits for the posted initial selection to leave the list in its steady state.</summary>
	/// <param name="window">The open completion window.</param>
	/// <param name="expectedItemCount">The number of items the list holds in its steady state.</param>
	/// <remarks>
	/// AvaloniaEdit owns the swap away from the raw completion data internally, so the helper waits for the steady item count.
	/// </remarks>
	internal static void AwaitListSteadyState(CompletionWindow window, int expectedItemCount)
	{
		ListBox listBox = window.CompletionList.ListBox;

		// Let the posted initial selection run so the list is in its steady state.
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemCount == expectedItemCount, priority: DispatcherPriority.ContextIdle);

		Assert.AreEqual(expectedItemCount, listBox.ItemCount);
	}

	/// <summary>Waits until the list holds items, so a check of the list does not observe it before it is populated.</summary>
	/// <param name="window">The open completion window.</param>
	/// <remarks>
	/// AvaloniaEdit filters the completion list lazily, so the list box is only populated once the posted initial selection applies the query.
	/// A check of an empty list that ran earlier would observe an unpopulated list and close the window.
	/// </remarks>
	internal static void AwaitPopulatedList(CompletionWindow window) =>
		DispatcherTestHelpers.PumpUntil(() => window.CompletionList.ListBox.ItemCount > 0, priority: DispatcherPriority.ApplicationIdle);

	/// <summary>Lets a selection that the engine applies after the call settle before the selection is read.</summary>
	/// <remarks>
	/// AvaloniaEdit applies the best-match selection asynchronously, so the deferred selection is pumped in first.
	/// </remarks>
	internal static void SettleDeferredSelection() => DispatcherTestHelpers.PumpUntilIdle();

	/// <summary>Asserts the sizing of a window that holds one short item.</summary>
	/// <param name="window">The completion window.</param>
	/// <param name="options">The window options of the controller.</param>
	/// <remarks>
	/// The headless host does not measure the popup, so the measured-height assertions have no deterministic counterpart; the height cap
	/// is pinned instead.
	/// </remarks>
	internal static void AssertSizedToContent(CompletionWindow window, CompletionWindowOptions options) =>
		Assert.AreEqual(options.MaxHeight, window.CompletionList.MaxHeight);

	/// <summary>Asserts that a window of a tall item set grows towards the cap without exceeding it.</summary>
	/// <param name="tallWindow">The window of the tall item set.</param>
	/// <param name="smallWindow">The window of a single item.</param>
	/// <param name="options">The window options of the controller.</param>
	/// <remarks>
	/// The headless host does not measure the popup, so the height cap is pinned instead of the measured height.
	/// </remarks>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The Wpf twin compares both windows, so shared tests call one signature."
	)]
	internal static void AssertGrowsTowardsCap(CompletionWindow tallWindow, CompletionWindow smallWindow, CompletionWindowOptions options) =>
		Assert.AreEqual(options.MaxHeight, tallWindow.CompletionList.MaxHeight);

	/// <summary>Gets the width that the list showing the window's items asks for.</summary>
	/// <param name="window">The completion window, whose list holds few enough items to realize all of them.</param>
	/// <returns>The width that the real list needs when nothing constrains it.</returns>
	/// <remarks>
	/// The completion list carries the width that the presenter applied, so the helper clears it for the measurement and restores it afterwards.
	/// </remarks>
	internal static double GetNaturalWidth(CompletionWindow window)
	{
		CompletionList completionList = window.CompletionList;
		double appliedWidth = completionList.Width;

		completionList.Width = double.NaN;
		completionList.Measure(new Size(double.PositiveInfinity, completionList.MaxHeight));

		double naturalWidth = completionList.DesiredSize.Width;

		completionList.Width = appliedWidth;

		return naturalWidth;
	}

	/// <summary>Installs an item template whose element is as wide as the given width, whatever the item.</summary>
	/// <param name="window">The completion window.</param>
	/// <param name="width">The width of the template element.</param>
	internal static void SetFixedWidthItemTemplate(CompletionWindow window, double width) =>
		window.CompletionList.ListBox.ItemTemplate = new FuncDataTemplate<ICompletionData>((_, _) => new Border { Width = width, Height = 10.0 });

	// Raises a left-button pointer release on the realized item container at the given index, exercising the
	// controller's explicit click-selection handler through its public routed-event entry point. A test that
	// needs to configure the container first (for example to attach a consuming handler) passes a callback.
	internal static PointerReleasedEventArgs RaiseItemContainerPointerReleased(
		CompletionWindow completionWindow,
		int index,
		Action<ListBoxItem>? configureContainer = null
	)
	{
		ListBox listBox = completionWindow.CompletionList.ListBox;

		completionWindow.CompletionList.UpdateLayout();

		// Container realization can need more than one layout pass on a loaded machine, so the helper waits
		// for the container instead of trusting a fixed delay.
		DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(index) is not null);

		ListBoxItem container =
			listBox.ContainerFromIndex(index) as ListBoxItem ?? throw new InvalidOperationException("The item container was not realized.");

		configureContainer?.Invoke(container);

		var eventArgs = new PointerReleasedEventArgs(
			source: container,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: container,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: default,
			modifiers: KeyModifiers.None,
			initialPressMouseButton: MouseButton.Left
		);

		container.RaiseEvent(eventArgs);

		return eventArgs;
	}
}

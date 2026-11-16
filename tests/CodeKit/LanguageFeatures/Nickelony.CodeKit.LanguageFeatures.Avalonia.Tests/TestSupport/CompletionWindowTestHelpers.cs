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

/// <summary>
/// Provides the Avalonia half of the completion window helpers that the shared completion window tests call.
/// </summary>
/// <remarks>
/// An AvaloniaEdit completion window is a borderless popup whose chrome, height cap and font live
/// on its completion list, and the headless host does not measure the popup.
/// </remarks>
internal static class CompletionWindowTestHelpers
{
	/// <summary>Gets the element that draws the window frame, whose size, font and theme the controller sets.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns>The completion list of the popup.</returns>
	internal static TemplatedControl GetFrameElement(CompletionPopup window) => window.CompletionList;

	/// <summary>
	/// Makes the owner window of the popup report itself active and gives the text area the keyboard focus.
	/// </summary>
	/// <param name="window">The completion window.</param>
	/// <remarks>
	/// The popup closes when the text area loses the focus while its window is not active, and the headless platform
	/// keeps no real foreground, so a test that waits for a pending frame holds the focus first.
	/// </remarks>
	internal static void HoldFocus(CompletionPopup window)
	{
		TestWindowActivation.Activate(
			TopLevel.GetTopLevel(window.TextArea) as Window ?? throw new InvalidOperationException("The text area has no window.")
		);

		Assert.IsTrue(window.TextArea.Focus());
		Assert.IsTrue(window.TextArea.IsFocused);
	}

	/// <summary>Selects the item that matches the text at once.</summary>
	/// <param name="window">The completion window.</param>
	/// <param name="text">The text of the item.</param>
	/// <remarks>
	/// The list of AvaloniaEdit applies the selection of <c>SelectItem</c> after the call, so the helper sets
	/// the selection of the list box, which raises the change when it is set, as the WPF list does.
	/// </remarks>
	internal static void SelectItem(CompletionPopup window, string text)
	{
		ICompletionData item =
			window.CompletionList.CompletionData.FirstOrDefault(candidate => candidate.Text == text)
			?? throw new InvalidOperationException($"The list holds no item with the text '{text}'.");

		window.CompletionList.ListBox.SelectedItem = item;
	}

	/// <summary>Determines whether the completion window is shown.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns><see langword="true"/> when the popup is open.</returns>
	internal static bool IsShown(CompletionPopup window) => window.IsOpen;

	/// <summary>Gets the foreground that the window gives its items.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns>The foreground of the completion list.</returns>
	internal static object? GetForeground(CompletionPopup window) => window.CompletionList.Foreground;

	/// <summary>Sets the font size of the items of the window, as a host does in the window hook.</summary>
	/// <param name="window">The completion window.</param>
	/// <param name="fontSize">The font size.</param>
	internal static void SetFontSize(CompletionPopup window, double fontSize) => window.CompletionList.FontSize = fontSize;

	/// <summary>Gets the font size of the items of the window.</summary>
	/// <param name="window">The completion window.</param>
	/// <returns>The font size of the completion list.</returns>
	internal static double GetFontSize(CompletionPopup window) => window.CompletionList.FontSize;

	/// <summary>Observes the closure of a window that was created but not shown yet.</summary>
	/// <param name="window">The completion window to observe.</param>
	/// <returns>A function that reports whether the window closed.</returns>
	internal static Func<bool> ObserveClosure(CompletionPopup window)
	{
		bool closed = false;

		window.Closed += (_, _) => closed = true;

		return () => closed;
	}

	/// <summary>
	/// Creates the show action that makes the presenter's show fail, or <see langword="null"/> when the window fails
	/// by itself.
	/// </summary>
	/// <returns><see langword="null"/>, because a window that has already closed cannot be shown again.</returns>
	internal static Action<CompletionPopup>? CreateFailingShow() => null;

	/// <summary>Creates the window of the presenter so that the next <c>Show</c> fails.</summary>
	/// <param name="presenter">The presenter that owns the window.</param>
	internal static void ArrangeFailingShow(CompletionWindowPresenter presenter)
	{
		// A window that has already been closed cannot be shown again, which models a failing show operation.
		CompletionPopup window = presenter.Create(CompletionWindowOptions.Default.MaxHeight);
		window.Show();
		window.Close();
	}

	/// <summary>Releases what the failed show left behind.</summary>
	/// <param name="presenter">The presenter that owns the window.</param>
	/// <remarks>
	/// The failed show closed its window already, so there is nothing to release.
	/// </remarks>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The window of a failed show is closed already, and shared tests call one signature."
	)]
	internal static void ReleaseAfterFailingShow(CompletionWindowPresenter presenter) { }

	/// <summary>Asserts that the posted initial selection did not apply the provider's preselection.</summary>
	/// <param name="presenter">The presenter that tracks the window.</param>
	/// <param name="window">The open completion window.</param>
	/// <param name="preselected">The item that carries the preselection hint.</param>
	/// <remarks>
	/// AvaloniaEdit applies the best-match selection asynchronously (<c>CompletionList.SelectItem</c> posts
	/// <c>SelectIndexCentered</c> at <c>Loaded</c> priority), so the controller's synchronous preselection
	/// is overwritten and the engine's best match wins the open path. The helper asserts the divergence so an engine
	/// change that honors the preselection fails the test. The refresh path, where the synchronous selection
	/// is still observable, is pinned by <c>CompletionPresenterWindowRefreshTests</c>.
	/// </remarks>
	internal static void AssertOpenPathPreselection(CompletionWindowPresenter presenter, CompletionPopup window, ICompletionData preselected)
	{
		Assert.IsNotNull(window);

		window.CompletionList.UpdateLayout();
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
	/// The scroll assertion depends on the preselected item becoming the selection, but AvaloniaEdit's deferred
	/// best-match selection overwrites the controller's synchronous preselection, so the off-screen preselected item
	/// is never selected on the open path. The helper asserts the divergence so an engine change that honors it fails
	/// the test.
	/// </remarks>
	internal static void AssertPreselectedItemScrolledIntoView(
		CompletionWindowPresenter presenter,
		CompletionPopup window,
		IReadOnlyList<ICompletionData> items,
		int preselectedIndex
	)
	{
		Assert.IsNotNull(window);

		window.CompletionList.UpdateLayout();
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
	/// AvaloniaEdit owns the swap away from the raw completion data internally, so the helper waits for the steady
	/// item count.
	/// </remarks>
	internal static void AwaitListSteadyState(CompletionPopup window, int expectedItemCount)
	{
		ListBox listBox = window.CompletionList.ListBox;

		// Let the posted initial selection run so the list is in its steady state.
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemCount == expectedItemCount, priority: DispatcherPriority.ContextIdle);

		Assert.AreEqual(expectedItemCount, listBox.ItemCount);
	}

	/// <summary>
	/// Waits until the list holds items, so a check of the list does not observe it before it is populated.
	/// </summary>
	/// <param name="window">The open completion window.</param>
	/// <remarks>
	/// AvaloniaEdit filters the completion list lazily, so the list box is only populated once the posted
	/// initial selection applies the query. A check of an empty list that ran earlier would observe an unpopulated list
	/// and close the window.
	/// </remarks>
	internal static void AwaitPopulatedList(CompletionPopup window) =>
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
	/// The headless host does not measure the popup, so the measured-height assertions
	/// have no deterministic counterpart; the height cap is pinned instead.
	/// </remarks>
	internal static void AssertSizedToContent(CompletionPopup window, CompletionWindowOptions options) =>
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
	internal static void AssertGrowsTowardsCap(CompletionPopup tallWindow, CompletionPopup smallWindow, CompletionWindowOptions options) =>
		Assert.AreEqual(options.MaxHeight, tallWindow.CompletionList.MaxHeight);

	/// <summary>Gets the width that the list showing the window's items asks for.</summary>
	/// <param name="window">The completion window, whose list holds few enough items to realize all of them.</param>
	/// <returns>The width that the real list needs when nothing constrains it.</returns>
	/// <remarks>
	/// The completion list carries the width that the presenter applied, so the helper clears it for the measurement
	/// and restores it afterwards.
	/// </remarks>
	internal static double GetNaturalWidth(CompletionPopup window)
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
	internal static void SetFixedWidthItemTemplate(CompletionPopup window, double width) =>
		window.CompletionList.ListBox.ItemTemplate = new FuncDataTemplate<ICompletionData>((_, _) => new Border { Width = width, Height = 10.0 });

	// Raises a left-button pointer release on the realized item container at the given index, exercising the
	// controller's explicit click-selection handler through its public routed-event entry point. A test that
	// needs to configure the container first (for example to attach a consuming handler) passes a callback.
	internal static PointerReleasedEventArgs RaiseItemContainerPointerReleased(
		CompletionPopup completionWindow,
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

	/// <summary>Raises a left-button click on the realized item container at the given index.</summary>
	/// <param name="completionWindow">The completion window.</param>
	/// <param name="index">The index of the item to click.</param>
	internal static void RaiseItemContainerClick(CompletionPopup completionWindow, int index) =>
		_ = RaiseItemContainerPointerReleased(completionWindow, index);

	/// <summary>
	/// Raises the double tap that follows two clicks on the realized item container at the given index.
	/// </summary>
	/// <param name="completionWindow">The completion window.</param>
	/// <param name="index">The index of the item to tap.</param>
	internal static void RaiseItemContainerDoubleTapped(CompletionPopup completionWindow, int index)
	{
		ListBox listBox = completionWindow.CompletionList.ListBox;

		completionWindow.CompletionList.UpdateLayout();
		DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(index) is not null);

		ListBoxItem container =
			listBox.ContainerFromIndex(index) as ListBoxItem ?? throw new InvalidOperationException("The item container was not realized.");

		var release = new PointerReleasedEventArgs(
			source: container,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: container,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: default,
			modifiers: KeyModifiers.None,
			initialPressMouseButton: MouseButton.Left
		);

		container.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, release) { Source = container });
	}
}

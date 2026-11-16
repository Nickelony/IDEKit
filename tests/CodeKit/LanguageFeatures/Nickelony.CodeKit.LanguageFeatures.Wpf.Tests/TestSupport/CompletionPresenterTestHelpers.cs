using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Provides the WPF half of the completion popup helpers that the shared completion popup tests call.
/// </summary>
internal static class CompletionPresenterTestHelpers
{
	/// <summary>Gets the element that draws the popup frame, whose size and theme the controller sets.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <returns>The border of the popup.</returns>
	internal static Border GetFrameElement(CompletionPopup popup) => popup.Frame;

	/// <summary>Gets the foreground that the popup gives its items.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <returns>The foreground that the border of the popup passes down to the list.</returns>
	internal static object? GetForeground(CompletionPopup popup) => TextElement.GetForeground(popup.Frame);

	/// <summary>Sets the font size of the items of the popup, as a host does in the popup hook.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <param name="fontSize">The font size.</param>
	internal static void SetFontSize(CompletionPopup popup, double fontSize) => popup.CompletionList.FontSize = fontSize;

	/// <summary>Gets the font size of the items of the popup.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <returns>The font size of the completion list.</returns>
	internal static double GetFontSize(CompletionPopup popup) => popup.CompletionList.FontSize;

	/// <summary>
	/// Makes the owner window of the popup report itself active and gives the text area the keyboard focus.
	/// </summary>
	/// <param name="popup">The completion popup.</param>
	/// <remarks>
	/// The popup closes when the text area loses the focus while its owner window is not active, and a hosted test window
	/// never takes the real foreground, so a test that waits for a pending frame holds the focus first.
	/// </remarks>
	internal static void HoldFocus(CompletionPopup popup)
	{
		TestWindowActivation.Activate(Window.GetWindow(popup.TextArea) ?? throw new InvalidOperationException("The text area has no window."));

		Assert.IsTrue(popup.TextArea.Focus());
		Assert.IsTrue(popup.TextArea.IsKeyboardFocused);
	}

	/// <summary>Selects the item that matches the text, as the list does when the caret types it.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <param name="text">The text of the item.</param>
	internal static void SelectItem(CompletionPopup popup, string text) => popup.CompletionList.SelectItem(text);

	/// <summary>Determines whether the completion popup is shown.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <returns><see langword="true"/> when the popup is open.</returns>
	internal static bool IsShown(CompletionPopup popup) => popup.IsOpen;

	/// <summary>Observes the closure of a popup that was created but not shown yet.</summary>
	/// <param name="popup">The completion popup to observe.</param>
	/// <returns>A function that reports whether the popup closed.</returns>
	internal static Func<bool> ObserveClosure(CompletionPopup popup)
	{
		bool closed = false;

		popup.Closed += (_, _) => closed = true;

		return () => closed;
	}

	/// <summary>
	/// Creates the show action that makes the presenter's show fail, or <see langword="null"/> when the popup fails
	/// by itself.
	/// </summary>
	/// <returns><see langword="null"/>, because a popup that has already closed cannot be shown again.</returns>
	internal static Action<CompletionPopup>? CreateFailingShow() => null;

	/// <summary>Creates the popup of the presenter so that the next <c>Show</c> fails.</summary>
	/// <param name="presenter">The presenter that owns the popup.</param>
	internal static void ArrangeFailingShow(CompletionPopupPresenter presenter)
	{
		// A popup that has already been closed cannot be shown again, which models a failing show operation.
		CompletionPopup popup = presenter.Create(CompletionPopupOptions.Default.MaxHeight);
		popup.Show();
		popup.Close();
	}

	/// <summary>Releases what the failed show left behind.</summary>
	/// <param name="presenter">The presenter that owns the popup.</param>
	/// <remarks>
	/// The failed WPF show closed its popup already, so there is nothing to release.
	/// </remarks>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The Avalonia twin releases the presenter, so shared tests call one signature."
	)]
	internal static void ReleaseAfterFailingShow(CompletionPopupPresenter presenter) { }

	/// <summary>Waits for the posted initial selection to apply the provider's preselection.</summary>
	/// <param name="presenter">The presenter that tracks the popup.</param>
	/// <param name="popup">The open completion popup.</param>
	/// <param name="preselected">The item that carries the preselection hint.</param>
	internal static void AssertOpenPathPreselection(CompletionPopupPresenter presenter, CompletionPopup popup, ICompletionData preselected)
	{
		// The posted context-idle selection applies the provider's preselection once the popup's
		// layout ran; both items match the one-character query, so the preselected one is available.
		DispatcherTestHelpers.PumpUntil(
			() => ReferenceEquals(popup.CompletionList.ListBox.SelectedItem, preselected),
			priority: DispatcherPriority.ApplicationIdle
		);

		Assert.IsTrue(presenter.IsPopupOpen);
	}

	/// <summary>
	/// Waits until the preselected item at the end of a long list is selected and realized in the list.
	/// </summary>
	/// <param name="presenter">The presenter that tracks the popup.</param>
	/// <param name="popup">The open completion popup.</param>
	/// <param name="items">The items of the popup.</param>
	/// <param name="preselectedIndex">The index of the preselected item.</param>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The Avalonia twin asserts on the presenter, so shared tests call one signature."
	)]
	internal static void AssertPreselectedItemScrolledIntoView(
		CompletionPopupPresenter presenter,
		CompletionPopup popup,
		IReadOnlyList<ICompletionData> items,
		int preselectedIndex
	)
	{
		ListBox listBox = popup.CompletionList.ListBox;

		DispatcherTestHelpers.PumpUntil(
			() => ReferenceEquals(listBox.SelectedItem, items[preselectedIndex]),
			priority: DispatcherPriority.ApplicationIdle
		);

		popup.Frame.UpdateLayout();

		// A realized container for the selected item proves the list scrolled to it: a virtualizing
		// list realizes only the visible items.
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(preselectedIndex) is not null);
	}

	/// <summary>Waits for the posted initial selection to leave the list in its steady state.</summary>
	/// <param name="popup">The open completion popup.</param>
	/// <param name="expectedItemCount">The number of items the list holds in its steady state.</param>
	internal static void AwaitListSteadyState(CompletionPopup popup, int expectedItemCount)
	{
		ListBox listBox = popup.CompletionList.ListBox;

		// Let the posted initial selection run so the list is in its steady state.
		DispatcherTestHelpers.PumpUntil(
			() => !ReferenceEquals(listBox.ItemsSource, popup.CompletionList.CompletionData),
			priority: DispatcherPriority.ContextIdle
		);

		Assert.AreEqual(expectedItemCount, listBox.Items.Count);
	}

	/// <summary>
	/// Waits until the list holds items, so a check of the list does not observe it before it is populated.
	/// </summary>
	/// <param name="popup">The open completion popup.</param>
	/// <remarks>
	/// The WPF list holds its items as soon as the popup is open, so there is nothing to wait for.
	/// </remarks>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The Avalonia twin waits on the popup, so shared tests call one signature."
	)]
	internal static void AwaitPopulatedList(CompletionPopup popup) { }

	/// <summary>Lets a selection that the engine applies after the call settle before the selection is read.</summary>
	/// <remarks>
	/// The WPF list applies its selection synchronously, so there is nothing to settle.
	/// </remarks>
	internal static void SettleDeferredSelection() { }

	/// <summary>Asserts the sizing of a popup that holds one short item.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <param name="options">The popup options of the controller.</param>
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The Avalonia twin pins the height cap of the options, so shared tests call one signature."
	)]
	internal static void AssertSizedToContent(CompletionPopup popup, CompletionPopupOptions options)
	{
		popup.Frame.UpdateLayout();

		// The popup is content-sized: a single item stays below the cap...
		Assert.IsGreaterThan(0.0, popup.Frame.ActualHeight, "The completion popup must be measured for this test.");
		Assert.IsLessThan(popup.Frame.MaxHeight, popup.Frame.ActualHeight, "A single item must stay below the cap.");
	}

	/// <summary>Asserts that a popup of a tall item set grows towards the cap without exceeding it.</summary>
	/// <param name="tallPopup">The popup of the tall item set.</param>
	/// <param name="smallPopup">The popup of a single item.</param>
	/// <param name="options">The popup options of the controller.</param>
	internal static void AssertGrowsTowardsCap(CompletionPopup tallPopup, CompletionPopup smallPopup, CompletionPopupOptions options)
	{
		tallPopup.Frame.UpdateLayout();

		Assert.AreEqual((double)options.MaxHeight, tallPopup.Frame.MaxHeight);
		Assert.IsLessThanOrEqualTo(tallPopup.Frame.MaxHeight, tallPopup.Frame.ActualHeight, "A tall popup must not exceed the cap.");

		Assert.IsGreaterThan(
			smallPopup.Frame.ActualHeight,
			tallPopup.Frame.ActualHeight,
			"The premise: both windows were measured, so the taller item set grows the popup."
		);
	}

	/// <summary>
	/// Gets the width that the list showing the popup's items asks for, with the border of the popup.
	/// </summary>
	/// <param name="popup">The completion popup, whose list holds few enough items to realize all of them.</param>
	/// <returns>The width that the real list needs when nothing constrains it.</returns>
	internal static double GetNaturalWidth(CompletionPopup popup)
	{
		ListBox listBox = popup.CompletionList.ListBox;

		listBox.Measure(new Size(double.PositiveInfinity, popup.Frame.MaxHeight));

		return listBox.DesiredSize.Width + popup.Frame.BorderThickness.Left + popup.Frame.BorderThickness.Right;
	}

	/// <summary>Installs an item template whose element is as wide as the given width, whatever the item.</summary>
	/// <param name="popup">The completion popup.</param>
	/// <param name="width">The width of the template element.</param>
	internal static void SetFixedWidthItemTemplate(CompletionPopup popup, double width)
	{
		popup.CompletionList.ListBox.ItemTemplate = (DataTemplate)
			XamlReader.Parse(
				"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">"
					+ $"<Border Width=\"{width.ToString(CultureInfo.InvariantCulture)}\" Height=\"10\" /></DataTemplate>"
			);
	}

	/// <summary>Raises a left-button click on the realized item container at the given index.</summary>
	/// <param name="completionPopup">The completion popup.</param>
	/// <param name="index">The index of the item to click.</param>
	internal static void RaiseItemContainerClick(CompletionPopup completionPopup, int index)
	{
		ListBox listBox = completionPopup.CompletionList.ListBox;

		completionPopup.Frame.UpdateLayout();
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(index) is not null);

		ListBoxItem container =
			listBox.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem
			?? throw new InvalidOperationException("The item container was not realized.");

		listBox.RaiseEvent(
			new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
			{
				RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent,
				Source = container,
			}
		);
	}

	// Applies the shared inline-based item template used by the click tests and waits for the second item
	// container, returning the list and the clicked Run.
	internal static (ListBox ListBox, Run Run) PrepareInlineTemplateClick(CompletionPopup completionPopup)
	{
		ListBox listBox = completionPopup.CompletionList.ListBox;

		// An inline-based item template makes the click's original source a Run, a non-visual ContentElement;
		// resolving the item container must not fall back to a visual-tree walk.
		listBox.ItemTemplate = (DataTemplate)
			XamlReader.Parse(
				"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">"
					+ "<TextBlock><Run Text=\"{Binding Text, Mode=OneWay}\" /></TextBlock></DataTemplate>"
			);

		completionPopup.Frame.UpdateLayout();

		// Container realization can need more than one layout pass on a loaded machine, so the helper waits
		// for the container instead of trusting a fixed delay.
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(1) is not null);

		completionPopup.Frame.UpdateLayout();

		ListBoxItem container =
			listBox.ItemContainerGenerator.ContainerFromIndex(1) as ListBoxItem
			?? throw new InvalidOperationException("The second item container was not realized.");

		TextBlock textBlock =
			WpfTestHost.FindVisualDescendants<TextBlock>(container).FirstOrDefault()
			?? throw new InvalidOperationException("The item template's TextBlock was not found.");

		return (listBox, textBlock.Inlines.OfType<Run>().First());
	}
}

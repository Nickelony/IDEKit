using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed partial class CompletionPresenterTooltipTests
{
	[TestMethod]
	public void Tooltip_StringDescription_IsShownAsWrappingTextBlock_WithoutScheduledRequests()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// The hooks carry no scheduled-request callback: tooltip support must not depend on scheduling.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					PumpPastTooltipDebounce(hosted.Completion);

					ToolTip tooltip = completionWindow.Tooltip;

					var content = tooltip.Content as TextBlock;

					Assert.IsNotNull(content, $"Expected a wrapping TextBlock but found {tooltip.Content?.GetType().Name ?? "null"}.");
					Assert.AreEqual(TextWrapping.Wrap, content.TextWrapping);
					Assert.AreEqual("A description that must wrap.", content.Text);

					// The presenter reports the tooltip it showed through the presentation state.
					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.AreEqual("A description that must wrap.", hosted.Controller.CurrentPresentation.TooltipContent!.Value.Content);
				}
			}
		}
	}

	[TestMethod]
	public void TooltipResolveDelay_OfThePresentation_HoldsBackTheDescriptionResolve()
	{
		int resolveCount = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController(
				hooks: CompletionTooltipTestHelpers.CreateCountingHooks(onResolve: () => resolveCount++),

				presentation: CreatePresentation() with
				{
					TooltipResolveDelay = TimeSpan.FromHours(1.0),
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(50.0));

					// The selection armed the debounce with the delay of the presentation, so the resolve has not run yet.
					Assert.IsTrue(hosted.Completion.IsTooltipUpdatePending);
					Assert.AreEqual(0, resolveCount);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_StringDescription_ShowsAtOnceAsWrappingTextBlock_BeforeTheDebouncedPass()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;

					completionWindow.CompletionList.SelectItem("sample");

					// The selection change itself writes the description, so moving through the list waits for no delay.
					var immediateContent = tooltip.Content as TextBlock;

					Assert.IsNotNull(immediateContent, $"Expected a TextBlock but found {tooltip.Content?.GetType().Name ?? "null"}.");
					Assert.AreEqual(TextWrapping.Wrap, immediateContent.TextWrapping);
					Assert.AreEqual("A description that must wrap.", immediateContent.Text);
					Assert.IsTrue(tooltip.IsOpen);
					Assert.IsTrue(hosted.Completion.IsTooltipUpdatePending, "The debounced pass has not run yet.");

					PumpPastTooltipDebounce(hosted.Completion);

					var debouncedContent = tooltip.Content as TextBlock;

					Assert.IsNotNull(debouncedContent);
					Assert.AreEqual(immediateContent.Text, debouncedContent.Text);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_ResolvedDescription_IsDisplayedAfterDebounce()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks { ResolveDescriptionAsync = (_, _) => Task.FromResult<object?>("resolved description") }
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					// No schedule initialization: the constructor creates the tooltip debouncer.
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					PumpPastTooltipDebounce(hosted.Completion);

					ToolTip tooltip = completionWindow.Tooltip;

					var content = tooltip.Content as TextBlock;

					Assert.IsNotNull(content);
					Assert.AreEqual("resolved description", content.Text);
					Assert.IsTrue(tooltip.IsOpen);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_NullDescriptionWithoutResolver_StaysHidden()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					PumpPastTooltipDebounce(hosted.Completion);

					ToolTip tooltip = completionWindow.Tooltip;

					Assert.IsFalse(tooltip.IsOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_NoSelectedItem_ClosesTheTooltipAndClearsTheState()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					PumpPastTooltipDebounce(hosted.Completion);

					ToolTip tooltip = completionWindow.Tooltip;
					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsTooltipVisible);

					// Clearing the selection drives the documented "no selected item" branch of the debounced
					// update: an already open tooltip closes and the presentation state resets.
					ListBox listBox =
						completionWindow.CompletionList.ListBox ?? throw new InvalidOperationException("The completion list box was not available.");

					listBox.SelectedItem = null;
					PumpPastTooltipDebounce(hosted.Completion);

					Assert.IsFalse(tooltip.IsOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.IsNull(hosted.Controller.CurrentPresentation.TooltipContent);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_ResolverReturningNullContent_HidesTheTooltip()
	{
		int resolverCalls = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ResolveDescriptionAsync = (_, _) =>
					{
						resolverCalls++;
						return Task.FromResult<object?>(null);
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					PumpPastTooltipDebounce(hosted.Completion);

					// The item's synchronous description was applied first; the resolver's null content then hides
					// the tooltip instead of leaving the previous content visible.
					Assert.AreEqual(1, resolverCalls);

					ToolTip tooltip = completionWindow.Tooltip;

					Assert.IsFalse(tooltip.IsOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.IsNull(hosted.Controller.CurrentPresentation.TooltipContent);
				}
			}
		}
	}

	[TestMethod]
	public void Dismiss_WithVisibleTooltip_HidesTheTooltipAndClearsThePresentation()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					PumpPastTooltipDebounce(hosted.Completion);

					ToolTip tooltip = completionWindow.Tooltip;
					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsTooltipVisible);

					// Closing the window hides the tooltip with the window and resets the presentation state.
					hosted.Completion.Dismiss();

					Assert.IsFalse(tooltip.IsOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsListVisible);
					Assert.IsNull(hosted.Presenter.ActiveWindow);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_NonStringDescription_IsAssignedUnchanged()
	{
		var content = new StackPanel();

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([new StubCompletionData("sample", content)], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					completionWindow.CompletionList.SelectItem("sample");
					PumpPastTooltipDebounce(hosted.Completion);

					// Non-string descriptions are opaque to the controller and are assigned to the tooltip unchanged
					// instead of being wrapped like string descriptions.
					ToolTip tooltip = completionWindow.Tooltip;

					Assert.AreSame(content, tooltip.Content);
					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.AreSame(content, hosted.Controller.CurrentPresentation.TooltipContent!.Value.Content);
				}
			}
		}
	}
}

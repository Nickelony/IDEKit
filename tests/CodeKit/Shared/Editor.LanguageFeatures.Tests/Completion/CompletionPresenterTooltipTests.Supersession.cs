using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Controls;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CompletionPresenterTooltipTests
{
#if !AVALONIA
	// AvaloniaEdit selects again after the open, and the timing of that second selection decides what the resolver counts and hides, so the test is stable only where the selection is synchronous.
	[TestMethod]
	public void Tooltip_ThrowingResolver_HidesTooltipAndDoesNotThrow()
	{
		var logger = new RecordingLogger();

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ResolveDescriptionAsync = (_, _) => throw new InvalidOperationException("Tooltip resolution failed."),
				},

				logger: logger
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					CompletionWindowTestHelpers.SelectItem(completionWindow, "sample");
					PumpPastTooltipDebounce(hosted.Completion);

					ToolTip tooltip = completionWindow.Tooltip;

					// A failing resolver closes the tooltip instead of escaping the timer callback, and reports the
					// documented tooltip event id.
					Assert.IsFalse(completionWindow.IsTooltipOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.IsNull(hosted.Controller.CurrentPresentation.TooltipContent);
					Assert.HasCount(1, logger.Entries);
					Assert.AreEqual(1001, logger.Entries[0].EventId.Id);
				}
			}
		}
	}
#endif // !AVALONIA

	[TestMethod]
	public void Tooltip_ResolverResultAfterCancel_IsNotApplied()
	{
		var completion = new TaskCompletionSource<object?>();

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(hooks: new CompletionPresenterHooks { ResolveDescriptionAsync = (_, _) => completion.Task });

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;

					CompletionWindowTestHelpers.SelectItem(completionWindow, "sample");
					PumpPastTooltipDebounce(hosted.Completion);

					// Cancel the in-flight tooltip update, then let the old resolver finish late.
					hosted.Completion.CancelTooltipUpdate();
					completion.TrySetResult("late resolved description");

					// Settle the dispatcher so the rejection continuation actually runs before the assertions instead
					// of depending on continuation scheduling luck.
					DispatcherTestHelpers.PumpUntilIdle();

					// The stale result must not reopen the tooltip or update the presentation state.
					Assert.IsFalse(completionWindow.IsTooltipOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.IsNull(hosted.Controller.CurrentPresentation.TooltipContent);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_CancelUpdate_CancelsTheTokenOfTheResolverInFlight()
	{
		var completion = new TaskCompletionSource<object?>();
		CancellationToken resolverToken = default;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ResolveDescriptionAsync = (_, token) =>
					{
						resolverToken = token;
						return completion.Task;
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					CompletionWindowTestHelpers.SelectItem(completionWindow, "sample");
					PumpPastTooltipDebounce(hosted.Completion);

					Assert.IsTrue(resolverToken.CanBeCanceled, "The resolver must receive the token of its update.");
					Assert.IsFalse(resolverToken.IsCancellationRequested);

					hosted.Completion.CancelTooltipUpdate();

					Assert.IsTrue(resolverToken.IsCancellationRequested, "Canceling the update must cancel the resolver that is still running.");

					completion.TrySetResult(null);
					DispatcherTestHelpers.PumpUntilIdle();
				}
			}
		}
	}

#if !AVALONIA
	// AvaloniaEdit selects again after the open, and the timing of that second selection decides what the resolver counts and hides, so the test is stable only where the selection is synchronous.
	[TestMethod]
	public void Tooltip_SelectionChangesWhileResolveIsInFlight_LateResultForThePreviousItemIsIgnored()
	{
		var firstResolution = new TaskCompletionSource<object?>();

		int resolveCount = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					// The first resolve stays in flight until the test completes it; later resolves finish
					// immediately so the new selection's tooltip is shown before the first one completes.
					ResolveDescriptionAsync = (_, _) =>
					{
						resolveCount++;
						return resolveCount == 1 ? firstResolution.Task : Task.FromResult<object?>("second description");
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh(
							[CreateItem("sample", description: null), CreateItem("second", description: null)],
							TextRange.FromBounds(0, 0)
						)
					);

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;

					// Selecting the first item starts a resolve that remains in flight.
					CompletionWindowTestHelpers.SelectItem(completionWindow, "sample");
					PumpPastTooltipDebounce(hosted.Completion);
					Assert.AreEqual(1, resolveCount);

					// Selecting another item supersedes the in-flight resolve instead of waiting for it: the
					// new selection's resolve runs and its content is applied.
					CompletionWindowTestHelpers.SelectItem(completionWindow, "second");
					PumpPastTooltipDebounce(hosted.Completion);

					Assert.AreEqual(2, resolveCount);

					var content = tooltip.Content as TextBlock;

					Assert.IsNotNull(content);
					Assert.AreEqual("second description", content.Text);
					Assert.AreEqual("second description", hosted.Controller.CurrentPresentation.TooltipContent!.Value.Content);

					// The superseded resolve ignores the canceled token and finishes late; its stale result
					// must not overwrite the newer selection's tooltip or presentation state.
					firstResolution.TrySetResult("late first description");
					DispatcherTestHelpers.PumpUntilIdle();

					var lateContent = tooltip.Content as TextBlock;

					Assert.IsNotNull(lateContent);
					Assert.AreEqual("second description", lateContent.Text);
					Assert.AreEqual("second description", hosted.Controller.CurrentPresentation.TooltipContent!.Value.Content);
					Assert.IsTrue(completionWindow.IsTooltipOpen);
				}
			}
		}
	}
#endif // !AVALONIA

#if !AVALONIA
	// AvaloniaEdit selects again after the open, and the timing of that second selection decides what the resolver counts and hides, so the test is stable only where the selection is synchronous.
	[TestMethod]
	public void Tooltip_SupersededResolverFailsLate_DoesNotClearTheNewerTooltip()
	{
		var logger = new RecordingLogger();
		var firstResolution = new TaskCompletionSource<object?>();

		int resolveCount = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					// The first resolve stays in flight until the test faults it; later resolves finish
					// immediately so the new selection's tooltip is shown before the first one fails.
					ResolveDescriptionAsync = (_, _) => ++resolveCount == 1 ? firstResolution.Task : Task.FromResult<object?>("second description"),
				},

				logger: logger
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh(
							[CreateItem("sample", description: null), CreateItem("second", description: null)],
							TextRange.FromBounds(0, 0)
						)
					);

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;

					CompletionWindowTestHelpers.SelectItem(completionWindow, "sample");
					PumpPastTooltipDebounce(hosted.Completion);
					Assert.AreEqual(1, resolveCount);

					CompletionWindowTestHelpers.SelectItem(completionWindow, "second");
					PumpPastTooltipDebounce(hosted.Completion);
					Assert.AreEqual(2, resolveCount);

					var content = tooltip.Content as TextBlock;

					Assert.IsNotNull(content);
					Assert.AreEqual("second description", content.Text);

					// The superseded resolve faults late; its failure must not close the newer tooltip or clear
					// the newer presentation state, though the failure is still logged with the tooltip event id.
					firstResolution.SetException(new InvalidOperationException("Stale tooltip failure."));
					DispatcherTestHelpers.PumpUntil(() => logger.Entries.Count > 0);

					Assert.IsTrue(completionWindow.IsTooltipOpen);
					Assert.AreEqual("second description", hosted.Controller.CurrentPresentation.TooltipContent!.Value.Content);
					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.HasCount(1, logger.Entries);
					Assert.AreEqual(1001, logger.Entries[0].EventId.Id);
				}
			}
		}
	}
#endif // !AVALONIA

	[TestMethod]
	public void Tooltip_ResolverRegisteringAfterCancellation_SkipsTheLateResult()
	{
		var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
		var resolverStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		bool observedCanceledRegistration = false;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ResolveDescriptionAsync = async (_, cancellationToken) =>
					{
						resolverStarted.TrySetResult();
						await completion.Task.ConfigureAwait(true);

						// The superseded resolve may still register on its canceled token; the registration must
						// observe cancellation instead of an ObjectDisposedException.
						using CancellationTokenRegistration registration = cancellationToken.Register(static () => { });
						observedCanceledRegistration = true;

						return (object?)"resolved too late";
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;

					CompletionWindowTestHelpers.SelectItem(completionWindow, "sample");
					PumpPastTooltipDebounce(hosted.Completion);
					resolverStarted.Task.GetAwaiter().GetResult();

					// Supersede the in-flight resolve, then let it finish; the late result must not be applied.
					hosted.Completion.CancelTooltipUpdate();
					completion.TrySetResult(null);
					DispatcherTestHelpers.PumpUntil(() => observedCanceledRegistration);

					Assert.IsTrue(observedCanceledRegistration);
					Assert.IsFalse(completionWindow.IsTooltipOpen);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_WindowClosedBeforeTheDebounce_DoesNotResolveIntoTheClosedWindow()
	{
		int resolveCount = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ResolveDescriptionAsync = (_, _) =>
					{
						resolveCount++;
						return Task.FromResult<object?>("late description");
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 0)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = GetCompletionTooltip(completionWindow);

					// The selection change schedules a debounced update whose delay has not elapsed yet.
					CompletionWindowTestHelpers.SelectItem(completionWindow, "sample");
					Assert.IsTrue(hosted.Completion.IsTooltipUpdatePending);

					// The close cancels the pending update with the window, so the closed window's tooltip is never
					// resolved or opened afterwards.
					hosted.Completion.Dismiss();

					DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(20.0));

					Assert.AreEqual(0, resolveCount);
					Assert.IsFalse(completionWindow.IsTooltipOpen);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_WindowReplacedWhileResolveIsInFlight_LateResultIsNotAppliedToTheClosedWindow()
	{
		var firstResolution = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
		var resolverStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		int resolveCount = 0;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ResolveDescriptionAsync = (_, _) =>
					{
						resolveCount++;

						if (resolveCount > 1)
							return Task.FromResult<object?>("second description");

						resolverStarted.TrySetResult();
						return firstResolution.Task;
					},
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample", description: null)], TextRange.FromBounds(0, 0)));

					CompletionPopup firstWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip firstTooltip = GetCompletionTooltip(firstWindow);

					CompletionWindowTestHelpers.SelectItem(firstWindow, "sample");
					PumpPastTooltipDebounce(hosted.Completion);
					resolverStarted.Task.GetAwaiter().GetResult();

					// The window is replaced while its tooltip resolve is still in flight; the resolved content
					// belongs to the closed window and must never surface again.
					hosted.Completion.Dismiss();
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("second", description: null)], TextRange.FromBounds(0, 0)));

					firstResolution.TrySetResult("late first description");
					DispatcherTestHelpers.PumpUntilIdle();

					Assert.IsFalse(firstWindow.IsTooltipOpen);
					Assert.AreNotEqual("late first description", (firstTooltip.Content as TextBlock)?.Text);
				}
			}
		}
	}
}

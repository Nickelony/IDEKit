#if AVALONIA
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionPresenterDisposalTests
{
	[TestMethod]
	public void Dispose_WhileARequestIsInFlight_CancelsTheTokenAndDiscardsTheDecision()
	{
		var provider = new ScriptedCompletionProvider();

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController(provider: provider);

		using (hosted.HostWindow)
		{
			using var request = new GatedCompletionRequest(hosted.Controller, provider);

			hosted.Controller.Dispose();

			Assert.IsTrue(request.Token.IsCancellationRequested);

			// A provider that ignores the token and returns a decision anyway must not open a popup on a disposed controller.
			request.Release();
			DispatcherTestHelpers.PumpUntil(() => request.Result.IsCompleted);

			Assert.IsFalse(request.Result.GetAwaiter().GetResult());
			Assert.IsNull(hosted.Presenter.ActivePopup);
		}
	}

	[TestMethod]
	public async Task PublicOperations_AfterDisposal_ReturnSafeDefaultsAndDoNotThrow()
	{
		var provider = new ScriptedCompletionProvider();

		using CompletionSession session = CreateController(CreateEditor(), provider: provider);

		CompletionController controller = session.Controller;
		CompletionPresenter completion = session.Completion;

		session.Dispose();

		controller.ScheduleRequest();
		controller.CancelScheduledRequest();
		completion.Dismiss();
		CompletionTooltipTestHelpers.CancelPendingUpdate(completion);
		controller.InvalidateRequests();
		controller.CancelInFlightRequest();
		completion.ScheduleDismissWhenEmpty();

		// State queries return safe defaults after disposal, and the calls above complete without throwing.
		Assert.IsNull(completion.PopupPresenter.ActivePopup);
		Assert.IsFalse(completion.OpenOrRefresh([], TextRange.FromBounds(0, 0)));
		Assert.IsFalse(completion.ApplyDirective(CompletionSessionDirective.None));

		// A request that starts after disposal is never admitted and reports its documented not-applied
		// result instead of touching the closed session.
		Assert.IsFalse(await controller.RequestAsync());
		Assert.IsEmpty(provider.Requests);
	}

	[TestMethod]
	public void Dispose_DropsPendingRequestAndTooltipDebounces_AndIsIdempotent()
	{
		int resolveCount = 0;
		var provider = new ScriptedCompletionProvider();

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: CompletionTooltipTestHelpers.CreateCountingHooks(onResolve: () => resolveCount++),
				provider: provider
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh([new StubCompletionData("sample", "Sample documentation.")], TextRange.FromBounds(0, 5))
					);

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					// Arm both debounces: the request timer, and, when the engine exposes a tooltip, the tooltip
					// timer through the selection change.
					hosted.Controller.ScheduleRequest();
					completionPopup.CompletionList.SelectItem("sample");

					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsRequestScheduled);

					hosted.Controller.Dispose();
					hosted.Controller.Dispose();
					hosted.Completion.Dispose();
					hosted.Completion.Dispose();

					// Disposal is idempotent and drops the armed debounces: the controller drops the request timer and
					// the presenter drops the tooltip timer, so pumping past both delays must not deliver the scheduled
					// request or the tooltip resolution.
					DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(50.0));

					Assert.IsEmpty(provider.Requests);
					Assert.AreEqual(0, resolveCount);
				}
			}
		}
	}

	[TestMethod]
	public void Dispose_WhileACommitWaitsForTheResolve_LeavesTheDocumentUnchanged()
	{
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController(text: "pr");

		using (hosted.HostWindow)
		{
			var item = new CompletionItem("print")
			{
				InsertText = "print",
				ResolveBeforeCommit = true,
				ResolveCallback = _ => gate.Task,
			};

			Assert.IsTrue(hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([item], TextRange.FromBounds(0, 2))));

			CompletionPopup completionPopup =
				hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

			// The popup is the presenter's, so its data is what the presenter built: the commit waits for the resolve that the gate holds.
			completionPopup.CompletionList.CompletionData[0].Complete(
				completionPopup.TextArea,
				new TextSegment { StartOffset = 0, Length = 2 },
				EventArgs.Empty
			);

			hosted.Controller.Dispose();
			hosted.Completion.Dispose();

			gate.SetResult(
				new CompletionItem("print") { InsertText = "print()", TextEdit = new CompletionTextEdit(new TextRange(0, 2), newText: "print()") }
			);

			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100.0));

			Assert.AreEqual("pr", completionPopup.TextArea.Document.Text);
		}
	}

	[TestMethod]
	public void TrackedPopup_ClosingItself_ResetsPopupAndTooltipState()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh([new StubCompletionData("sample", "Sample documentation.")], TextRange.FromBounds(0, 5))
					);

					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsListVisible);

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					// Closing the popup without going through the controller models a popup that closes itself, for
					// example after a commit, Escape, or focus loss.
					completionPopup.Close();

					Assert.IsNull(hosted.Presenter.ActivePopup);
					Assert.IsNull(hosted.Completion.PopupPresenter.ActivePopup);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsListVisible);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);
					Assert.IsNull(hosted.Controller.CurrentPresentation.TooltipContent);
				}
			}
		}
	}

	[TestMethod]
	public void Dismiss_WithTrackedPopup_ReportsTheClosureOnceAndClearsState()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					int closedCount = 0;
					hosted.Presenter.PopupClosed += (_, _) => closedCount++;

					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh([new StubCompletionData("sample", "Sample documentation.")], TextRange.FromBounds(0, 5))
					);

					Assert.IsTrue(hosted.Controller.CurrentPresentation.IsListVisible);

					hosted.Completion.Dismiss();

					// Dismiss funnels the cleanup through the presenter's close, so the popup is dropped,
					// its closure is reported once, and the presentation is cleared without a duplicate pass.
					Assert.IsNull(hosted.Presenter.ActivePopup);
					Assert.AreEqual(1, closedCount);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsListVisible);
					Assert.IsFalse(hosted.Controller.CurrentPresentation.IsTooltipVisible);

					// A second close has nothing left to clean up and must not report the closure again.
					hosted.Completion.Dismiss();

					Assert.AreEqual(1, closedCount);
				}
			}
		}
	}

	[TestMethod]
	public void Dispose_WhenPopupIsOpen_ClosesThePopupAndClearsState()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			Assert.IsTrue(hosted.Completion.OpenOrRefresh([new StubCompletionData("sample", "Sample documentation.")], TextRange.FromBounds(0, 5)));
			Assert.IsTrue(hosted.Controller.CurrentPresentation.IsListVisible);

			hosted.Controller.Dispose();
			hosted.Completion.Dispose();

			Assert.IsNull(hosted.Presenter.ActivePopup);
			Assert.IsNull(hosted.Completion.PopupPresenter.ActivePopup);
			Assert.IsFalse(hosted.Controller.CurrentPresentation.IsListVisible);
		}
	}

	[TestMethod]
	public void OpenOrRefresh_AfterDisposal_WithItems_ReturnsFalseAndOpensNothing()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			hosted.Controller.Dispose();
			hosted.Completion.Dispose();

			// The non-empty call is the disposal path the empty-list coverage does not reach: it must report its
			// documented not-applied result and must not create a popup.
			Assert.IsFalse(hosted.Completion.OpenOrRefresh([new StubCompletionData("item")], TextRange.FromBounds(0, 1)));
			Assert.IsFalse(hosted.Presenter.IsPopupOpen);
			Assert.IsNull(hosted.Completion.PopupPresenter.ActivePopup);
		}
	}

	[TestMethod]
	public void ScheduleDismissWhenEmpty_WithItemsPresent_KeepsThePopupOpen()
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(
						hosted.Completion.OpenOrRefresh([new StubCompletionData("sample", "Sample documentation.")], TextRange.FromBounds(0, 5))
					);

					CompletionPopup completionPopup =
						hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					AwaitPopulatedList(completionPopup);
					hosted.Completion.ScheduleDismissWhenEmpty();
					DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(50.0));

					// The posted empty-list check ran, but the list still has items, so the popup stays open.
					Assert.IsTrue(hosted.Presenter.IsPopupOpen);
				}
			}
		}
	}
}

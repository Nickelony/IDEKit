#if AVALONIA
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies which closes of the completion popup end the session, so that the answer of a request in flight
/// does not reopen a popup that the user closed.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionPresenterSessionEndTests
{
	// The request offset is the end of "string.", where a server names the members of the table.
	private const string MemberAccess = "string.";

	[TestMethod]
	public void PopupClosedByTheUser_WhileANewerRequestIsInFlight_LeavesTheLateAnswerUnshown()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		session.Popup.Close();
		session.Answer();

		Assert.IsFalse(session.Second.GetAwaiter().GetResult());
		Assert.IsNull(session.Hosted.Presenter.ActivePopup);
		Assert.IsFalse(session.Hosted.Controller.CurrentPresentation.IsListVisible);
	}

	[TestMethod]
	public void ItemCommitted_WhileANewerRequestIsInFlight_LeavesTheLateAnswerUnshown()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		session.Popup.CompletionList.RequestInsertion(EventArgs.Empty);
		session.Answer();

		Assert.IsFalse(session.Second.GetAwaiter().GetResult());
		Assert.IsNull(session.Hosted.Presenter.ActivePopup);
		Assert.AreEqual("string.rep", session.Hosted.Editor.Text);
	}

	[TestMethod]
	public void PopupReplacedByTheAppliedDecision_WhileANewerRequestIsInFlight_KeepsTheLateAnswer()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		// The presenter closes the old popup itself while it opens the one of the decision, which is not the user ending the session.
		session.Hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([new CompletionItem("other")], new TextRange(0, 0)));
		session.Answer();

		Assert.IsTrue(session.Second.GetAwaiter().GetResult());
		Assert.IsNotNull(session.Hosted.Presenter.ActivePopup);
	}

	[TestMethod]
	public void DismissByTheHost_WhileANewerRequestIsInFlight_LeavesTheRequestValid()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		session.Hosted.Completion.Dismiss();
		session.Answer();

		// The host asked only for a close, as the remark of the method says, so the answer still opens a popup.
		Assert.IsTrue(session.Second.GetAwaiter().GetResult());
	}

	[TestMethod]
	public void PopupReplacedByTheAppliedDecision_WhileARequestIsScheduled_KeepsTheScheduledRequest()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		session.Hosted.Controller.ScheduleRequest();
		session.Hosted.Completion.ApplyDirective(CompletionSessionDirective.Open([new CompletionItem("other")], new TextRange(0, 0)));

		// The replacement belongs to the answer that is being applied, and the typing that scheduled the request is newer than that answer.
		Assert.IsTrue(session.Hosted.Controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void ADecisionThatClosesThePopup_WhileARequestIsScheduled_KeepsTheScheduledRequest()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		session.Hosted.Controller.ScheduleRequest();
		session.Hosted.Completion.ApplyDirective(CompletionSessionDirective.Close);

		Assert.IsNull(session.Hosted.Presenter.ActivePopup);
		Assert.IsTrue(session.Hosted.Controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void AnEmptyAnswerThatClosesThePopup_KeepsTheRequestThatNewerTypingScheduled()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight(secondAnswersNothing: true);

		session.Hosted.Controller.ScheduleRequest();
		session.Answer();

		Assert.IsFalse(session.Second.GetAwaiter().GetResult());
		Assert.IsNull(session.Hosted.Presenter.ActivePopup);
		Assert.IsTrue(session.Hosted.Controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void DismissByTheHost_CancelsTheScheduledRequest()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		session.Hosted.Controller.ScheduleRequest();
		session.Hosted.Completion.Dismiss();

		Assert.IsFalse(session.Hosted.Controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void PopupClosedByTheUser_CancelsTheScheduledRequest()
	{
		using var session = SessionWithAnOpenPopupAndASecondRequestInFlight();

		session.Hosted.Controller.ScheduleRequest();
		session.Popup.Close();

		Assert.IsFalse(session.Hosted.Controller.CurrentPresentation.IsRequestScheduled);
	}

	private static Session SessionWithAnOpenPopupAndASecondRequestInFlight(bool secondAnswersNothing = false)
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		int requestCount = 0;

		var provider = new ScriptedCompletionProvider
		{
			Answer = async (_, _) =>
			{
				// The second request waits, so the test closes the popup while that request is in flight.
				if (++requestCount == 2)
				{
					await gate.Task.ConfigureAwait(true);

					if (secondAnswersNothing)
						return [];
				}

				return [MemberItem("byte"), MemberItem("rep"), MemberItem("find")];
			},
		};

		// A long debounce keeps the requests that the typed letters schedule from superseding the ones the test starts.
		var hosted = CreateHostedEditorController(
			options: s_fastOptions with
			{
				RequestDebounceDelay = TimeSpan.FromHours(1.0),
			},

			text: MemberAccess,
			configureEditor: editor => editor.TextArea.Caret.Offset = MemberAccess.Length,
			provider: provider
		);

		Task<bool> first = hosted.Controller.RequestAsync();
		DispatcherTestHelpers.PumpUntil(() => first.IsCompleted);

		hosted.Editor.TextArea.PerformTextInput("r");

		CompletionPopup popup = hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The first answer opened no popup.");

		// The initial selection is posted after the popup opens, and the commit path needs an item to insert.
		DispatcherTestHelpers.PumpUntil(
			() => popup.CompletionList.ListBox.SelectedItem is ICompletionData { Text: "rep" },
			timeout: null,
			priority: DispatcherPriority.ApplicationIdle
		);

		Task<bool> second = hosted.Controller.RequestAsync();

		return new Session(hosted, popup, second, gate);
	}

	private static CompletionItem MemberItem(string label) =>
		new(label) { TextEdit = new CompletionTextEdit(new TextRange(MemberAccess.Length, 0), newText: label) };

	private sealed class Session(
		(
			TextEditor Editor,
			CompletionController Controller,
			CompletionPopupPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) hosted,

		CompletionPopup popup,
		Task<bool> second,
		TaskCompletionSource gate
	) : IDisposable
	{
		internal (
			TextEditor Editor,
			CompletionController Controller,
			CompletionPopupPresenter Presenter,
			HostWindow HostWindow,
			CompletionPresenter Completion
		) Hosted { get; } = hosted;

		internal CompletionPopup Popup { get; } = popup;

		internal Task<bool> Second { get; } = second;

		/// <summary>
		/// Lets the provider answer the second request and waits until the controller applied or discarded the answer.
		/// </summary>
		internal void Answer()
		{
			gate.SetResult();
			DispatcherTestHelpers.PumpUntil(() => Second.IsCompleted);
		}

		public void Dispose()
		{
			gate.TrySetResult();

			Hosted.Controller.Dispose();
			Hosted.Completion.Dispose();
			Hosted.HostWindow.Dispose();
		}
	}
}

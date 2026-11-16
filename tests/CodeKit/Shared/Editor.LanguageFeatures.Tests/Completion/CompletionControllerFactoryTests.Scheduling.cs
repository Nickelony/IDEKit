#if AVALONIA
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CompletionControllerFactoryTests
{
	[TestMethod]
	public void Dismiss_CancelsScheduledRequest()
	{
		var provider = new ScriptedCompletionProvider();

		CompletionSession session = CreateController(CreateEditor(), provider: provider);
		CompletionController controller = session.Controller;

		try
		{
			controller.ScheduleRequest();
			Assert.IsTrue(controller.CurrentPresentation.IsRequestScheduled);

			// A popup close cancels pending completion work, including a request that has not fired yet.
			session.Completion.Dismiss();

			Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);

			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(50.0));

			Assert.IsEmpty(provider.Requests);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void TheAnswerThatOpensThePopup_KeepsTheRequestThatNewerTypingScheduled()
	{
		const string memberAccess = "string.";

		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		int requestCount = 0;

		var provider = new ScriptedCompletionProvider
		{
			Answer = async (_, _) =>
			{
				// The first answer is slow and, as a server that truncates its list answers, carries items for the empty word only.
				if (++requestCount == 1)
					await gate.Task.ConfigureAwait(true);

				return [new CompletionItem("read"), new CompletionItem("rem"), new CompletionItem("byte")];
			},
		};

		var hosted = CreateHostedEditorController(
			options: s_fastOptions with
			{
				RequestDebounceDelay = TimeSpan.FromMilliseconds(200.0),
			},

			text: memberAccess,
			configureEditor: editor => editor.TextArea.Caret.Offset = memberAccess.Length,
			provider: provider
		);

		try
		{
			Task<bool> first = hosted.Controller.RequestAsync();

			// One character at a time, as the keyboard types, so each typed character reaches the controller.
			hosted.Editor.TextArea.PerformTextInput("r");
			DispatcherTestHelpers.PumpUntil(() => hosted.Controller.CurrentPresentation.IsRequestScheduled);

			hosted.Editor.TextArea.PerformTextInput("e");
			DispatcherTestHelpers.PumpUntil(() => hosted.Controller.CurrentPresentation.IsRequestScheduled);

			gate.SetResult();
			DispatcherTestHelpers.PumpUntil(() => first.IsCompleted);

			Assert.IsTrue(first.GetAwaiter().GetResult());
			Assert.IsTrue(hosted.Presenter.IsPopupOpen);

			Assert.IsTrue(
				hosted.Controller.CurrentPresentation.IsRequestScheduled,
				"Opening the popup canceled the request that the typing scheduled."
			);

			// The scheduled request asks again for the word typed since, which is how a list that the server truncated reaches the whole word.
			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 2);
		}
		finally
		{
			hosted.Controller.Dispose();
			hosted.Completion.Dispose();
			hosted.HostWindow.Dispose();
		}
	}
}

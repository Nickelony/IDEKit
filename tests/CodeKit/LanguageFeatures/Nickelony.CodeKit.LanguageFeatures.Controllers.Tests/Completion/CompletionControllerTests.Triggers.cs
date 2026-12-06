using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

public sealed partial class CompletionControllerTests
{
	[TestMethod]
	public void HandleCharacterTyped_LetterInCode_SchedulesARequestAtTheCaretAfterTheLetter()
	{
		using var host = new CompletionControllerTestHost(text: "pr");
		using CompletionController controller = host.CreateController();

		host.Type("i");
		controller.HandleCharacterTyped('i', host.CaretOffset);

		Assert.IsTrue(controller.CurrentPresentation.IsRequestScheduled);
		Assert.IsEmpty(host.Provider.Requests);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay);

		// The word request ran after the debounce, as an invoked request at the caret after the letter.
		Assert.AreEqual("pri", host.Provider.Requests.Single().DocumentText);
		Assert.AreEqual(3, host.Provider.Requests[0].CaretOffset);
		Assert.AreEqual(CompletionContext.Invoked, host.Provider.Requests[0].Context);
	}

	[TestMethod]
	public void HandleCharacterTyped_LetterThenSpaceWithinTheDebounce_RequestsNothing()
	{
		using var host = new CompletionControllerTestHost(text: "pr");
		using CompletionController controller = host.CreateController();

		host.Type("i");
		controller.HandleCharacterTyped('i', host.CaretOffset);
		host.Type(" ");
		controller.HandleCharacterTyped(' ', host.CaretOffset);

		// The space resolves to no trigger, so it cancels nothing; the word request runs and finds no word at the caret.
		Assert.IsTrue(controller.CurrentPresentation.IsRequestScheduled);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay);

		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_LetterThenACharacterTheScopeHookAnswersAsComment_RequestsNothing()
	{
		using var host = new CompletionControllerTestHost(text: "pr")
		{
			GetScopeAt = offset => offset > 3 ? CompletionScopeKinds.Comment : CompletionScopeKinds.Code,
		};

		using CompletionController controller = host.CreateController();

		host.Type("i");
		controller.HandleCharacterTyped('i', host.CaretOffset);
		host.Type("1");
		controller.HandleCharacterTyped('1', host.CaretOffset);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay);

		// The caret still ends the word "pri1", so only the scope can stop the request.
		Assert.IsEmpty(host.Provider.Requests);
	}

	[TestMethod]
	public void HandleCharacterTyped_LetterThenADigit_RequestsOnceForTheGrownWord()
	{
		using var host = new CompletionControllerTestHost(text: "pr");
		using CompletionController controller = host.CreateController();

		host.Type("i");
		controller.HandleCharacterTyped('i', host.CaretOffset);
		host.Type("1");
		controller.HandleCharacterTyped('1', host.CaretOffset);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay);

		// A digit inside an identifier resolves to no trigger, and the word request still finds the word at the caret.
		Assert.AreEqual("pri1", host.Provider.Requests.Single().DocumentText);
		Assert.AreEqual(4, host.Provider.Requests[0].CaretOffset);
	}

	[TestMethod]
	public void ScheduleRequest_AfterALetterAndASpace_StillRequestsAtTheCaret()
	{
		using var host = new CompletionControllerTestHost(text: "pr");
		using CompletionController controller = host.CreateController();

		host.Type("i");
		controller.HandleCharacterTyped('i', host.CaretOffset);
		host.Type(" ");
		controller.ScheduleRequest();

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay);

		// A host that schedules the request itself asked for a request at the caret, whatever stands before it.
		Assert.AreEqual("pri ", host.Provider.Requests.Single().DocumentText);
		Assert.AreEqual(4, host.Provider.Requests[0].CaretOffset);
	}

	[TestMethod]
	public void HandleCharacterTyped_FailingScopeHookWhenTheScheduledRequestRuns_IsContainedAndLogged()
	{
		bool isFailing = false;

		using var host = new CompletionControllerTestHost(text: "pr")
		{
			GetScopeAt = _ => isFailing ? throw new InvalidOperationException("The scope hook failed.") : CompletionScopeKinds.Code,
		};

		using CompletionController controller = host.CreateController();

		host.Type("i");
		controller.HandleCharacterTyped('i', host.CaretOffset);

		isFailing = true;
		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay);

		Assert.IsEmpty(host.Provider.Requests);
		Assert.AreEqual(1003, host.Logger.Entries.Single().EventId.Id);
	}

	[TestMethod]
	public void HandleCharacterTyped_LetterInAComment_SchedulesNothingUnderTheDefaultPolicy()
	{
		List<int> scopeOffsets = [];

		using var host = new CompletionControllerTestHost(text: "-- pri")
		{
			GetScopeAt = offset =>
			{
				scopeOffsets.Add(offset);
				return CompletionScopeKinds.Comment;
			},
		};

		using CompletionController controller = host.CreateController();

		controller.HandleCharacterTyped('i', 6);
		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay * 5);

		// The hook received the caret after the letter, and a comment is not a word scope of the default policy.
		Assert.AreSequenceEqual([6], scopeOffsets);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
		Assert.IsEmpty(host.Provider.Requests);
	}

	[TestMethod]
	[DataRow(CompletionScopeKinds.Code)]
	[DataRow(CompletionScopeKinds.Comment)]
	[DataRow(CompletionScopeKinds.StringLiteral)]
	public void HandleCharacterTyped_TriggerCharacter_RequestsAtOnceInEveryScope(CompletionScopeKinds scope)
	{
		using var host = new CompletionControllerTestHost(text: "string.")
		{
			Provider = new ScriptedCompletionProvider { TriggerCharacters = ['.'] },
			GetScopeAt = _ => scope,
			Options = CompletionControllerOptions.Default with { DebounceDelay = TimeSpan.FromMinutes(10.0) },
		};

		using CompletionController controller = host.CreateController();

		controller.HandleCharacterTyped('.', 7);

		// The debounce is ten minutes, so only the immediate path can have asked the provider.
		Assert.AreEqual(CompletionContext.ForCharacter('.'), host.Provider.Requests.Single().Context);
		Assert.AreEqual("string.", host.Provider.Requests[0].DocumentText);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_TriggerCharacterAfterALetter_CancelsTheScheduledWordRequest()
	{
		using var host = new CompletionControllerTestHost { Provider = new ScriptedCompletionProvider { TriggerCharacters = ['.'] } };
		using CompletionController controller = host.CreateController();

		controller.HandleCharacterTyped('a', 1);

		Assert.IsTrue(controller.CurrentPresentation.IsRequestScheduled);

		controller.HandleCharacterTyped('.', 2);
		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay * 5);

		// The word request the letter scheduled never ran, so the request of the trigger character stays the newest one.
		Assert.AreEqual(CompletionContext.ForCharacter('.'), host.Provider.Requests.Single().Context);
	}

	[TestMethod]
	public void HandleCharacterTyped_TriggerRequestSupersededByTheNextKeystroke_IsCanceledAndItsAnswerIsDiscarded()
	{
		using var host = new CompletionControllerTestHost { Provider = new ScriptedCompletionProvider { TriggerCharacters = ['.'] } };
		using CompletionController controller = host.CreateController();

		var first = new CompletionControllerTestHost.GatedAnswer("stale");

		host.Provider.Answer = (request, cancellationToken) =>
			host.Provider.Requests.Count == 1
				? first.AnswerAsync(request, cancellationToken)
				: Task.FromResult<IReadOnlyList<CompletionItem>>([new CompletionItem("fresh")]);

		controller.HandleCharacterTyped('.', 1);
		host.Dispatcher.PumpUntil(() => first.Started.IsCompleted);
		controller.HandleCharacterTyped('.', 2);
		host.Dispatcher.PumpUntil(() => host.Presenter.Applied.Count == 1);

		Assert.IsTrue(first.Token.IsCancellationRequested);

		// The superseded provider ignores its token and answers late; its items must not replace the newer list's.
		first.Release();
		host.Dispatcher.PumpUntilIdle();

		Assert.HasCount(1, host.Presenter.Applied);
		Assert.AreEqual("fresh", host.Presenter.Applied[0].Items![0].Label);
	}

	[TestMethod]
	public void HandleCharacterTyped_FailingScopeHook_IsContainedAndLogged()
	{
		using var host = new CompletionControllerTestHost { GetScopeAt = static _ => throw new InvalidOperationException("The scope hook failed.") };
		using CompletionController controller = host.CreateController();

		controller.HandleCharacterTyped('a', 1);

		Assert.AreEqual(1003, host.Logger.Entries.Single().EventId.Id);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_ScopeAnsweringNone_SuppressesTriggerCharactersToo()
	{
		using var host = new CompletionControllerTestHost
		{
			Provider = new ScriptedCompletionProvider { TriggerCharacters = ['.'] },
			GetScopeAt = static _ => CompletionScopeKinds.None,
		};

		using CompletionController controller = host.CreateController();

		controller.HandleCharacterTyped('a', 1);
		controller.HandleCharacterTyped('.', 2);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay * 5);

		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_ManualPolicy_OpensNothingAndTheHostStillRequests()
	{
		using var host = new CompletionControllerTestHost
		{
			Provider = new ScriptedCompletionProvider { TriggerCharacters = ['.'], Answer = ScriptedCompletionProvider.Answering("member").Answer },
			Options = CompletionControllerOptions.Default with { Triggers = CompletionTriggerPolicy.Manual },
		};

		using CompletionController controller = host.CreateController();

		controller.HandleCharacterTyped('a', 1);
		controller.HandleCharacterTyped('.', 2);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay * 5);

		Assert.IsEmpty(host.Provider.Requests);

		Assert.IsTrue(host.RunToCompletion(controller.RequestAsync()));
		Assert.HasCount(1, host.Provider.Requests);
	}

	[TestMethod]
	public void HandleCharacterTyped_ProviderWithoutTriggerCharacters_TreatsADotAsNoWord()
	{
		using var host = new CompletionControllerTestHost();
		using CompletionController controller = host.CreateController();

		controller.HandleCharacterTyped('.', 1);
		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay * 5);

		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_AfterTheDocumentSwap_RequestsNothing()
	{
		int scopeReads = 0;

		using var host = new CompletionControllerTestHost
		{
			Provider = new ScriptedCompletionProvider { TriggerCharacters = ['.'] },

			GetScopeAt = _ =>
			{
				scopeReads++;
				return CompletionScopeKinds.Code;
			},
		};

		using CompletionController controller = host.CreateController();

		controller.HandleDocumentReplaced();

		controller.HandleCharacterTyped('.', 1);
		controller.HandleCharacterTyped('a', 2);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay * 5);

		// The character is not even evaluated, so the scope hook of the host is not asked.
		Assert.AreEqual(0, scopeReads);
		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_AfterDisposal_RequestsNothing()
	{
		int scopeReads = 0;

		using var host = new CompletionControllerTestHost
		{
			Provider = new ScriptedCompletionProvider { TriggerCharacters = ['.'] },

			GetScopeAt = _ =>
			{
				scopeReads++;
				return CompletionScopeKinds.Code;
			},
		};

		CompletionController controller = host.CreateController();

		controller.Dispose();

		controller.HandleCharacterTyped('.', 1);
		controller.HandleCharacterTyped('a', 2);

		host.Dispatcher.Advance(CompletionControllerTestHost.s_debounceDelay * 5);

		// The character is not even evaluated, so the scope hook of the host is not asked.
		Assert.AreEqual(0, scopeReads);
		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}
}

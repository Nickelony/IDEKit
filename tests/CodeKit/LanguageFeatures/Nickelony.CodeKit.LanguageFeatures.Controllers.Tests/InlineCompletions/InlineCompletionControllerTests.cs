using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class InlineCompletionControllerTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("inline-test.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(250.0);

	private static InlineCompletionItem Item(string insertText, TextRange? range = null) => new(insertText, range);

	[TestMethod]
	public void AnEdit_AsksOnceAfterTheDebounceDelay_WithTheCaretAndTheAutomaticKind()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		for (int keystroke = 0; keystroke < 3; keystroke++)
		{
			host.Type(controller, "x");
			host.Dispatcher.Advance(TimeSpan.FromMilliseconds(100.0));
		}

		Assert.IsEmpty(host.Provider.Requests);

		host.Dispatcher.Advance(s_debounceDelay);

		PendingRequest request = Assert.ContainsSingle(host.Provider.Requests);

		Assert.AreEqual(
			new InlineCompletionRequest(DocumentUri, documentText: "foxxx", caretOffset: 5, triggerKind: InlineCompletionTriggerKind.Automatic),
			request.Request
		);
	}

	[TestMethod]
	public void AnAnswer_ShowsTheTextAfterTheCaretTheRangeDoesNotHoldYet()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for i = 1, 10 do end", new TextRange(0, 2))];
		host.Ask(controller);

		InlineCompletionGhost ghost = host.LastShown!.Value;

		Assert.AreEqual(2, ghost.Offset);
		Assert.AreEqual("r i = 1, 10 do end", ghost.Text);
		Assert.AreEqual(0, ghost.Index);
		Assert.AreEqual(1, ghost.Count);
		Assert.AreEqual(ghost, controller.Current);
	}

	[TestMethod]
	public void ARangeThatRunsPastTheCaret_ShowsOnlyWhatTheTextAfterTheCaretDoesNotHold_AndAcceptingReplacesIt()
	{
		using var host = new Host { Text = "foo()", Caret = 4 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("foo(bar)", new TextRange(0, 5))];
		host.Ask(controller);

		Assert.AreEqual("bar", host.LastShown!.Value.Text);

		Assert.IsTrue(controller.Accept());

		Assert.AreEqual((new TextRange(4, 1), "bar)"), Assert.ContainsSingle(host.Replacements));
		Assert.AreEqual("foo(bar)", host.Text);
	}

	[TestMethod]
	public void ARangeThatRunsPastTheCaret_AcceptsTheWordsOfTheShownText()
	{
		using var host = new Host { Text = "foo()", Caret = 4 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("foo(bar, baz)", new TextRange(0, 5))];
		host.Ask(controller);

		Assert.AreEqual("bar, baz", host.LastShown!.Value.Text);

		Assert.IsTrue(controller.AcceptNextWord());
		Assert.AreEqual((new TextRange(4, 0), "bar"), host.Replacements[^1]);
		Assert.AreEqual(", baz", controller.Current!.Value.Text);

		Assert.IsTrue(controller.AcceptNextWord());
		Assert.IsTrue(controller.AcceptNextWord());
		Assert.IsFalse(controller.AcceptNextWord());
		Assert.AreEqual("foo(bar, baz)", host.Text);
	}

	[TestMethod]
	public void ASuggestionThatAddsNothingTheTextAfterTheCaretDoesNotHold_IsLeftOut()
	{
		using var host = new Host { Text = "foo()", Caret = 4 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("foo()", new TextRange(0, 5))];
		host.Ask(controller);

		Assert.IsNull(controller.Current);
		Assert.IsNull(host.LastShown);
	}

	[TestMethod]
	public void TypingTheLastShownCharacterOfARangeThatRunsPastTheCaret_EndsTheSuggestion()
	{
		using var host = new Host { Text = "foo()", Caret = 4 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("foo(ab)", new TextRange(0, 5))];
		host.Ask(controller);

		host.Type(controller, "a");

		Assert.AreEqual(new InlineCompletionGhost(Offset: 5, Text: "b", Index: 0, Count: 1), controller.Current);

		host.Type(controller, "b");

		Assert.IsNull(controller.Current);
	}

	[TestMethod]
	public void AnItemWithoutARange_InsertsAtTheCaret()
	{
		using var host = new Host { Text = "x = ", Caret = 4 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("nil")];
		host.Ask(controller);

		Assert.AreEqual("nil", host.LastShown!.Value.Text);
	}

	[TestMethod]
	public void ASuggestionThatDoesNotContinueTheTextBeforeTheCaret_IsLeftOut()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("while", new TextRange(0, 2)), Item("format", new TextRange(0, 2)), Item("x", new TextRange(1, 0))];
		host.Ask(controller);

		Assert.AreEqual(1, host.LastShown!.Value.Count);
		Assert.AreEqual("rmat", host.LastShown!.Value.Text);
	}

	[TestMethod]
	public void ASnippet_IsShownAsTheTextOfItsDefaultValues()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [new InlineCompletionItem("for ${1:i} = 1, ${2:n} do end", new TextRange(0, 2)) { IsSnippet = true }];
		host.Ask(controller);

		Assert.AreEqual("r i = 1, n do end", host.LastShown!.Value.Text);
	}

	[TestMethod]
	public void AnEmptyAnswer_RemovesTheSuggestion_AndANullAnswerKeepsIt()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		host.Provider.Answer = null;
		controller.Trigger();
		host.Settle();

		Assert.IsNotNull(controller.Current);

		host.Provider.Answer = [];
		controller.Trigger();
		host.Settle();

		Assert.IsNull(controller.Current);
		Assert.IsNull(host.LastShown);
	}

	[TestMethod]
	public void TheInvokedKind_AsksAtOnce()
	{
		using var host = new Host { Text = "", Caret = 0 };
		using InlineCompletionController controller = host.Create();

		controller.Trigger();

		Assert.AreEqual(InlineCompletionTriggerKind.Invoked, Assert.ContainsSingle(host.Provider.Requests).Request.TriggerKind);
	}

	[TestMethod]
	public void AnAnswerThatArrivesAfterAnEdit_IsDropped_AndItsTokenIsCanceled()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Hold = true;
		controller.Trigger();

		PendingRequest request = Assert.ContainsSingle(host.Provider.Requests);

		host.Type(controller, "x");

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([Item("fox", new TextRange(0, 2))]);
		host.Settle();

		Assert.IsNull(controller.Current);
	}

	[TestMethod]
	public void AnAnswerThatArrivesAfterTheCaretMoved_IsDropped()
	{
		using var host = new Host { Text = "fo\nbar", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Hold = true;
		controller.Trigger();

		PendingRequest request = Assert.ContainsSingle(host.Provider.Requests);

		host.Caret = 5;
		controller.HandleCaretMoved();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([Item("for", new TextRange(0, 2))]);
		host.Settle();

		Assert.IsNull(controller.Current);
	}

	[TestMethod]
	public void TypingTheNextCharacters_KeepsTheSuggestion_ShortensIt_AndAsksNothing()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for i", new TextRange(0, 2))];
		host.Ask(controller);

		host.Type(controller, "r");
		host.Dispatcher.Advance(s_debounceDelay * 2);

		Assert.AreEqual(new InlineCompletionGhost(Offset: 3, Text: " i", Index: 0, Count: 1), controller.Current);
		Assert.HasCount(1, host.Provider.Requests);

		host.Type(controller, " ");

		Assert.AreEqual("i", controller.Current!.Value.Text);
	}

	[TestMethod]
	public void TypingTheLastCharacter_EndsTheSuggestion_AndAsksAgain()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);
		host.Provider.Answer = [];

		host.Type(controller, "r");

		Assert.IsNull(controller.Current);

		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void TypingACharacterTheSuggestionDoesNotContinueWith_RemovesIt_AndAsksAgain()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		host.Type(controller, "x");

		Assert.IsNull(controller.Current);
		Assert.IsNull(host.LastShown);

		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void AnEditThatReplacesTextAtTheCaret_RemovesTheSuggestion_EvenWhenItsTextContinuesIt()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		// The range of the edit has a length, so the edit removed a character, and it is no continuation of the shown text.
		host.Text = "fr";
		controller.HandleTextChanged(new TextIncrementalEdit(new TextRange(1, 1), "r"));
		host.Caret = 2;
		controller.HandleCaretMoved();

		Assert.IsNull(controller.Current);

		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void AnEditElsewhere_AndACaretMoveToAnotherPlace_RemoveTheSuggestion()
	{
		using var host = new Host { Text = "fo\nbar", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		host.Caret = 5;
		controller.HandleCaretMoved();

		Assert.IsNull(controller.Current);

		host.Caret = 2;
		host.Ask(controller);

		Assert.IsNotNull(controller.Current);

		controller.HandleTextChanged(new TextIncrementalEdit(new TextRange(3, 0), "z"));

		Assert.IsNull(controller.Current);
	}

	[TestMethod]
	public void ADefaultEdit_ReadsAsAnEditThatInsertedNothing_AndRemovesTheSuggestion()
	{
		using var host = new Host { Text = "fo", Caret = 0 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		Assert.IsNotNull(controller.Current);

		// The default value of the struct holds no text, and the caret is at its offset, but it still must not throw.
		controller.HandleTextChanged(default);

		Assert.IsNull(controller.Current);
	}

	[TestMethod]
	public void Accept_ReplacesTheRestOfTheRange_AsOneEdit_AndAsksForNoNewSuggestion()
	{
		using var host = new Host { Text = "fo()", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for x", new TextRange(0, 4))];
		host.Ask(controller);

		Assert.IsTrue(controller.Accept());

		Assert.AreEqual((new TextRange(2, 2), "r x"), Assert.ContainsSingle(host.Replacements));
		Assert.IsNull(controller.Current);

		host.Dispatcher.Advance(s_debounceDelay * 2);

		Assert.HasCount(1, host.Provider.Requests);
	}

	[TestMethod]
	public void AcceptNextWord_InsertsOneWordAtTheCaret_AndKeepsTheRest()
	{
		using var host = new Host { Text = "x = ", Caret = 4 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("foo(bar, baz)")];
		host.Ask(controller);

		Assert.IsTrue(controller.AcceptNextWord());
		Assert.AreEqual((new TextRange(4, 0), "foo"), host.Replacements[^1]);
		Assert.AreEqual("(bar, baz)", controller.Current!.Value.Text);

		Assert.IsTrue(controller.AcceptNextWord());
		Assert.AreEqual("(", host.Replacements[^1].Text);

		Assert.IsTrue(controller.AcceptNextWord());
		Assert.AreEqual("bar", host.Replacements[^1].Text);

		Assert.IsTrue(controller.AcceptNextWord());
		Assert.AreEqual(",", host.Replacements[^1].Text);

		Assert.IsTrue(controller.AcceptNextWord());
		Assert.AreEqual(" baz", host.Replacements[^1].Text);

		// The last word accepts the whole suggestion.
		Assert.IsTrue(controller.AcceptNextWord());
		Assert.AreEqual(")", host.Replacements[^1].Text);
		Assert.IsNull(controller.Current);
		Assert.AreEqual("x = foo(bar, baz)", host.Text);
	}

	[TestMethod]
	public void ShowNextAndShowPrevious_StepThroughTheAnswersAndWrap()
	{
		using var host = new Host { Text = "f", Caret = 1 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 1)), Item("function", new TextRange(0, 1)), Item("fn", new TextRange(0, 1))];
		host.Ask(controller);

		Assert.AreEqual(new InlineCompletionGhost(Offset: 1, Text: "or", Index: 0, Count: 3), controller.Current);

		Assert.IsTrue(controller.ShowNext());
		Assert.AreEqual(new InlineCompletionGhost(Offset: 1, Text: "unction", Index: 1, Count: 3), controller.Current);

		controller.ShowNext();
		controller.ShowNext();

		Assert.AreEqual(0, controller.Current!.Value.Index);

		controller.ShowPrevious();

		Assert.AreEqual(new InlineCompletionGhost(Offset: 1, Text: "n", Index: 2, Count: 3), controller.Current);
	}

	[TestMethod]
	public void TypingAlong_KeepsOnlyTheAnswersThatContinueWithTheTypedText()
	{
		using var host = new Host { Text = "f", Caret = 1 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 1)), Item("function", new TextRange(0, 1))];
		host.Ask(controller);
		controller.ShowNext();

		host.Type(controller, "u");

		Assert.AreEqual(new InlineCompletionGhost(Offset: 2, Text: "nction", Index: 0, Count: 1), controller.Current);
	}

	[TestMethod]
	public void Dismiss_RemovesTheSuggestion_CancelsTheScheduledAsk_AndReportsWhetherOneWasOnShow()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		Assert.IsFalse(controller.Dismiss());

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		Assert.IsTrue(controller.Dismiss());
		Assert.IsNull(controller.Current);
		Assert.IsNull(host.LastShown);

		// A dismissed ask stays canceled, and the next edit asks again.
		host.Type(controller, "x");
		Assert.IsFalse(controller.Dismiss());

		host.Dispatcher.Advance(s_debounceDelay * 2);

		Assert.HasCount(1, host.Provider.Requests);

		host.Type(controller, "y");
		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void TheMembersThatActOnASuggestion_ReturnFalseWithoutOne()
	{
		using var host = new Host();
		using InlineCompletionController controller = host.Create();

		Assert.IsFalse(controller.Accept());
		Assert.IsFalse(controller.AcceptNextWord());
		Assert.IsFalse(controller.ShowNext());
		Assert.IsFalse(controller.ShowPrevious());
		Assert.IsEmpty(host.Replacements);
	}

	[TestMethod]
	public void ASuggestionForACaretThatMovedWithoutAReport_IsNotAccepted()
	{
		using var host = new Host { Text = "fo\nbar", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		host.Caret = 5;

		Assert.IsFalse(controller.Accept());
		Assert.IsNull(controller.Current);
		Assert.IsEmpty(host.Replacements);
	}

	[TestMethod]
	public void IsEnabled_False_RemovesTheSuggestionAndAsksNothing_UntilTurnedOn()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		controller.IsEnabled = false;

		Assert.IsNull(controller.Current);

		host.Type(controller, "x");
		controller.Trigger();
		host.Dispatcher.Advance(s_debounceDelay * 2);

		Assert.HasCount(1, host.Provider.Requests);

		controller.IsEnabled = true;
		controller.Trigger();

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheSuggestion_AndRetiresTheController()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		controller.HandleDocumentReplaced();

		Assert.IsNull(controller.Current);

		controller.Trigger();
		host.Type(controller, "x");
		host.Dispatcher.Advance(s_debounceDelay * 2);

		Assert.HasCount(1, host.Provider.Requests);
	}

	[TestMethod]
	public void AFailingRequest_KeepsTheSuggestion_AndLogsTheFailure()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		host.Provider.Failure = new InvalidOperationException("boom");
		controller.Trigger();
		host.Settle();

		Assert.IsNotNull(controller.Current);
		Assert.IsTrue(host.Logger.Entries.Any(entry => entry.EventId.Id == 1150));
	}

	[TestMethod]
	public void AFailingHook_IsContainedAndLogged()
	{
		using var host = new Host
		{
			Text = "fo",
			Caret = 2,
			ShowFailure = new InvalidOperationException("show"),
		};

		using InlineCompletionController controller = host.Create();

		host.Provider.Answer = [Item("for", new TextRange(0, 2))];
		host.Ask(controller);

		Assert.IsTrue(host.Logger.Entries.Any(entry => entry.EventId.Id == 1151));
	}

	[TestMethod]
	public void Dispose_CallsDetachOnce_AndStopsAsking()
	{
		using var host = new Host { Text = "fo", Caret = 2 };
		InlineCompletionController controller = host.Create();

		controller.Dispose();
		controller.Dispose();

		host.Type(controller, "x");
		host.Dispatcher.Advance(s_debounceDelay * 2);

		Assert.AreEqual(1, host.DetachCount);
		Assert.IsEmpty(host.Provider.Requests);
	}

	[TestMethod]
	public void Constructor_RejectsMissingArguments()
	{
		using var host = new Host();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineCompletionController(documentUri: null!, provider: host.Provider, hooks: host.Hooks(), dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineCompletionController(DocumentUri, provider: null!, hooks: host.Hooks(), dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineCompletionController(DocumentUri, provider: host.Provider, hooks: host.Hooks(), dispatcher: null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineCompletionController(DocumentUri, provider: host.Provider, hooks: null!, dispatcher: host.Dispatcher)
		);

		InlineCompletionControllerHooks hooks = host.Hooks();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineCompletionController(
				DocumentUri,
				provider: host.Provider,

				hooks: new InlineCompletionControllerHooks
				{
					GetText = hooks.GetText,
					GetCaretOffset = hooks.GetCaretOffset,
					ShowGhost = hooks.ShowGhost,
					ReplaceText = null!,
				},

				dispatcher: host.Dispatcher
			)
		);
	}

	[TestMethod]
	public void DebounceDelay_RejectsANegativeValue()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			InlineCompletionControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed class PendingRequest(InlineCompletionRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<InlineCompletionItem>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal InlineCompletionRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<InlineCompletionItem>?> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is shown.
		internal void Complete(IReadOnlyList<InlineCompletionItem>? items) => _answer.TrySetResult(items);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private sealed class ScriptedProvider : IInlineCompletionProvider
	{
		internal List<PendingRequest> Requests { get; } = [];

		internal IReadOnlyList<InlineCompletionItem>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal bool Hold { get; set; }

		public Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
			InlineCompletionRequest request,
			CancellationToken cancellationToken = default
		)
		{
			var pending = new PendingRequest(request, cancellationToken);
			Requests.Add(pending);

			if (!Hold)
			{
				if (Failure is { } failure)
					pending.Fail(failure);
				else
					pending.Complete(Answer);
			}

			return pending.Answer;
		}
	}

	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal ScriptedProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = string.Empty;

		internal int Caret { get; set; }

		internal InlineCompletionGhost? LastShown { get; private set; }

		internal List<(TextRange Range, string Text)> Replacements { get; } = [];

		internal Exception? ShowFailure { get; init; }

		internal int DetachCount { get; private set; }

		internal InlineCompletionControllerHooks Hooks()
		{
			return new InlineCompletionControllerHooks
			{
				GetText = () => Text,
				GetCaretOffset = () => Caret,

				ShowGhost = ghost =>
				{
					LastShown = ghost;

					if (ShowFailure is { } failure)
						throw failure;
				},

				// The host applies the replacement to its text and reports it like any other edit, as an editor does.
				ReplaceText = (range, text) =>
				{
					Replacements.Add((range, text));

					Text = Text[..range.Offset] + text + Text[range.EndOffset..];
					Caret = range.Offset + text.Length;

					_reportsTo?.HandleTextChanged(new TextIncrementalEdit(range, text));
				},

				Detach = () => DetachCount++,
			};
		}

		private InlineCompletionController? _reportsTo;

		internal InlineCompletionController Create()
		{
			var controller = new InlineCompletionController(
				DocumentUri,
				Provider,
				hooks: Hooks(),
				Dispatcher,

				options: InlineCompletionControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);

			_reportsTo = controller;

			return controller;
		}

		// Types text at the caret and reports the edit the way an editor does.
		internal void Type(InlineCompletionController controller, string text)
		{
			int offset = Caret;

			Text = Text[..offset] + text + Text[offset..];
			Caret = offset + text.Length;

			controller.HandleTextChanged(new TextIncrementalEdit(new TextRange(offset, 0), text));
			controller.HandleCaretMoved();
		}

		// Asks now and pumps until the answer is applied.
		internal void Ask(InlineCompletionController controller)
		{
			controller.Trigger();
			Settle();
		}

		internal void Settle()
		{
			var stopwatch = System.Diagnostics.Stopwatch.StartNew();

			while (stopwatch.Elapsed < TimeSpan.FromMilliseconds(100.0))
			{
				Dispatcher.PumpUntilIdle();
				Thread.Sleep(5);
			}

			Dispatcher.PumpUntilIdle();
		}

		public void Dispose()
		{
			Logger.Dispose();
			Dispatcher.Dispose();
		}
	}
}

using Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class LinkedEditingControllerTests
{
	// The name stands at 0 to 4, 7 to 11 and 14 to 18.
	private const string Source = "name = name + name";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("linked-test.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(150.0);

	private static readonly TextRange[] s_names = [new(0, 4), new(7, 4), new(14, 4)];

	private static LinkedEditingRanges Names(string? pattern = null) => new(s_names, pattern);

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_ForTheCaret_AndShowsTheRangesInTextOrder()
	{
		using var host = new Host { Caret = 2 };
		host.Provider.Answer = new LinkedEditingRanges([s_names[2], s_names[0], s_names[1]]);

		using LinkedEditingController controller = host.Create();

		Assert.IsEmpty(host.Provider.Requests);

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(new LinkedEditingRangeRequest(DocumentUri, Source, 2), host.Provider.Requests[0].Request);
		Assert.AreSequenceEqual(s_names, host.Shown[0]);
		Assert.AreSequenceEqual(s_names, controller.LinkedRanges);
	}

	[TestMethod]
	public void ATypedCharacterInARange_IsWrittenIntoTheOtherRanges_AndTheRangesGrow()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Type(controller, offset: 4, removed: 0, inserted: "x");

			Assert.AreEqual("namex = namex + namex", host.Text);
			Assert.AreSequenceEqual([new TextRange(0, 5), new TextRange(8, 5), new TextRange(16, 5)], controller.LinkedRanges);

			IReadOnlyList<TextIncrementalEdit> batch = Assert.ContainsSingle(host.Applied);

			Assert.HasCount(2, batch);
			Assert.AreEqual(new TextIncrementalEdit(new TextRange(12, 0), "x"), batch[0]);
			Assert.AreEqual(new TextIncrementalEdit(new TextRange(19, 0), "x"), batch[1]);
		}
	}

	[TestMethod]
	public void ATypedCharacterInTheMiddleRange_EditsTheRangesOnBothSides()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Caret = 9;
			host.Type(controller, offset: 9, removed: 0, inserted: "Z");

			Assert.AreEqual("naZme = naZme + naZme", host.Text);
			Assert.AreSequenceEqual([new TextRange(0, 5), new TextRange(8, 5), new TextRange(16, 5)], controller.LinkedRanges);
		}
	}

	[TestMethod]
	public void ADeletedCharacter_ShortensEveryRange()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Type(controller, offset: 3, removed: 1, inserted: string.Empty);

			Assert.AreEqual("nam = nam + nam", host.Text);
			Assert.AreSequenceEqual([new TextRange(0, 3), new TextRange(6, 3), new TextRange(12, 3)], controller.LinkedRanges);
		}
	}

	[TestMethod]
	public void ASelectedNameReplacedByPastedText_ReplacesTheNameEverywhere()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Type(controller, offset: 0, removed: 4, inserted: "count");

			Assert.AreEqual("count = count + count", host.Text);
			Assert.AreSequenceEqual([new TextRange(0, 5), new TextRange(8, 5), new TextRange(16, 5)], controller.LinkedRanges);
		}
	}

	[TestMethod]
	public void AnEmptiedName_StaysLinked_AndTheNextTypedCharacterFillsEveryRange()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Type(controller, offset: 0, removed: 4, inserted: string.Empty);

			Assert.AreEqual(" =  + ", host.Text);
			Assert.AreSequenceEqual([new TextRange(0, 0), new TextRange(3, 0), new TextRange(6, 0)], controller.LinkedRanges);

			host.Type(controller, offset: 0, removed: 0, inserted: "q");

			Assert.AreEqual("q = q + q", host.Text);
		}
	}

	[TestMethod]
	public void AnEditThatBreaksTheWordPattern_EndsTheLinking_AndKeepsWhatWasTyped()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Type(controller, offset: 2, removed: 0, inserted: " ");

			Assert.AreEqual("na me = name + name", host.Text);
			Assert.IsEmpty(host.Applied);
			Assert.IsEmpty(controller.LinkedRanges);
			Assert.IsEmpty(host.Shown[^1]);
		}
	}

	[TestMethod]
	public void TheWordPatternOfTheProvider_DecidesWhichContentStaysLinked()
	{
		using var host = new Host { Caret = 2 };
		host.Provider.Answer = Names("[a-z]+");

		using LinkedEditingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Type(controller, offset: 4, removed: 0, inserted: "s");
		Assert.AreEqual("names = names + names", host.Text);

		host.Type(controller, offset: 5, removed: 0, inserted: "1");

		Assert.AreEqual("names1 = names + names", host.Text, "A digit does not match, so the digit stays and no other range follows.");
		Assert.IsEmpty(controller.LinkedRanges);
	}

	[TestMethod]
	public void AWordPatternThatIsNotARegularExpression_FallsBackToTheDefault()
	{
		using var host = new Host { Caret = 2 };
		host.Provider.Answer = Names("[unclosed");

		using LinkedEditingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);
		host.Type(controller, offset: 4, removed: 0, inserted: "-");

		Assert.AreEqual("name- = name- + name-", host.Text);
	}

	[TestMethod]
	public void AnEditBetweenTheRanges_MovesTheRangesBehindIt_AndWritesNothing()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			// A change that does not move the caret into a range, such as one made by another tool, so the caret keeps the link.
			host.Text = "name   = name + name";
			controller.HandleTextChanged(new TextIncrementalEdit(new TextRange(5, 0), "  "));

			Assert.AreEqual("name   = name + name", host.Text);
			Assert.IsEmpty(host.Applied);
			Assert.AreSequenceEqual([new TextRange(0, 4), new TextRange(9, 4), new TextRange(16, 4)], controller.LinkedRanges);
		}
	}

	[TestMethod]
	public void AnEditThatOverlapsARangePartly_EndsTheLinking()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Type(controller, offset: 3, removed: 3, inserted: string.Empty);

			Assert.IsEmpty(host.Applied);
			Assert.IsEmpty(controller.LinkedRanges);
		}
	}

	[TestMethod]
	public void TheCaretMovingInsideTheRanges_KeepsTheLinking_AndAsksNothing()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			int asked = host.Provider.Requests.Count;

			host.Caret = 9;
			controller.HandleCaretMoved();
			host.Caret = 18;
			controller.HandleCaretMoved();

			host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
			host.Settle();

			Assert.HasCount(asked, host.Provider.Requests);
			Assert.HasCount(3, controller.LinkedRanges);
		}
	}

	[TestMethod]
	public void TheCaretLeavingTheRanges_EndsTheLinking_AndAsksOnceTheCaretRests()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Provider.Answer = null;

			host.Caret = 5;
			controller.HandleCaretMoved();

			Assert.IsEmpty(controller.LinkedRanges);
			Assert.IsEmpty(host.Shown[^1]);
			Assert.HasCount(1, host.Provider.Requests);

			host.Dispatcher.Advance(s_debounceDelay);

			Assert.HasCount(2, host.Provider.Requests);
			Assert.AreEqual(5, host.Provider.Requests[1].Request.CaretOffset);
		}
	}

	[TestMethod]
	public void AChangeTheHostCannotDescribe_EndsTheLinking_AndAsksAgain()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Text = "something else entirely";
			controller.HandleTextChanged();

			Assert.IsEmpty(controller.LinkedRanges);

			host.Dispatcher.Advance(s_debounceDelay);

			Assert.HasCount(2, host.Provider.Requests);
			Assert.AreEqual("something else entirely", host.Provider.Requests[1].Request.DocumentText);
		}
	}

	[TestMethod]
	public void AnAnswerArrivingAfterAnEdit_IsDropped_AndItsTokenIsCanceled()
	{
		using var host = new Host { Caret = 2 };
		using LinkedEditingController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		PendingRequest request = host.StartHeldRequest(controller);

		controller.HandleTextChanged();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete(Names());
		host.Settle();

		Assert.IsEmpty(controller.LinkedRanges);
	}

	[TestMethod]
	public void AnAnswerThatLinksNothing_LeavesNothingLinked()
	{
		(string Description, LinkedEditingRanges? Answer, int Caret)[] answers =
		[
			("null", null, 2),
			("one range", new LinkedEditingRanges([s_names[0]]), 2),
			("overlapping ranges", new LinkedEditingRanges([new TextRange(0, 4), new TextRange(2, 4)]), 2),
			("a range beyond the text", new LinkedEditingRanges([s_names[0], new TextRange(30, 4)]), 2),
			("a caret outside every range", Names(), 5),
		];

		foreach ((string description, LinkedEditingRanges? answer, int caret) in answers)
		{
			using var host = new Host { Caret = caret };
			host.Provider.Answer = answer;

			using LinkedEditingController controller = host.Create();

			host.Dispatcher.PumpUntilIdle();
			host.Settle();

			Assert.IsEmpty(controller.LinkedRanges, description);
		}
	}

	[TestMethod]
	public void ARequestThatFails_LinksNothing_AndIsLogged()
	{
		using var host = new Host { Caret = 2 };
		host.Provider.Failure = new InvalidOperationException("The server failed.");

		using LinkedEditingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1154));

		Assert.IsEmpty(controller.LinkedRanges);
	}

	[TestMethod]
	public void AnApplyHookThatThrows_EndsTheLinking_AndIsLogged()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.ApplyFailure = new InvalidOperationException("The edits overlap.");

			host.Type(controller, offset: 4, removed: 0, inserted: "x");

			Assert.IsEmpty(controller.LinkedRanges);
			Assert.IsTrue(host.Logger.Entries.Any(entry => entry.EventId.Id == 1155));
		}
	}

	[TestMethod]
	public void TheChangeEventsOfTheAppliedEdits_AreNotReadAsEditsOfTheUser()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			host.Type(controller, offset: 4, removed: 0, inserted: "x");
			host.Type(controller, offset: 5, removed: 0, inserted: "y");

			Assert.AreEqual("namexy = namexy + namexy", host.Text);
			Assert.HasCount(2, host.Applied);
			Assert.AreSequenceEqual([new TextRange(0, 6), new TextRange(9, 6), new TextRange(18, 6)], controller.LinkedRanges);
		}
	}

	[TestMethod]
	public void IsEnabled_False_EndsTheLinking_AndIgnoresEdits_AndTrueAsksAtOnce()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			controller.IsEnabled = false;

			Assert.IsEmpty(controller.LinkedRanges);
			Assert.IsEmpty(host.Shown[^1]);

			host.Type(controller, offset: 4, removed: 0, inserted: "x");
			host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
			host.Settle();

			Assert.AreEqual("namex = name + name", host.Text);
			Assert.IsEmpty(host.Applied);
			Assert.HasCount(1, host.Provider.Requests);

			host.Provider.Answer = null;
			controller.IsEnabled = true;

			host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);
		}
	}

	[TestMethod]
	public void HandleDocumentReplaced_EndsTheLinking_AndRetiresTheController()
	{
		using Host host = Linked(out LinkedEditingController controller);

		using (controller)
		{
			controller.HandleDocumentReplaced();
			controller.HandleDocumentReplaced();

			Assert.IsEmpty(controller.LinkedRanges);

			host.Type(controller, offset: 4, removed: 0, inserted: "x");
			controller.HandleCaretMoved();
			host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
			host.Settle();

			Assert.IsEmpty(host.Applied);
			Assert.HasCount(1, host.Provider.Requests);
			Assert.AreEqual(0, host.DetachCount);
		}
	}

	[TestMethod]
	public void Dispose_CallsDetachOnce_AndLaterCallsDoNothing()
	{
		using var host = new Host();
		LinkedEditingController controller = host.Create();

		controller.Dispose();
		controller.Dispose();

		controller.HandleTextChanged();
		controller.HandleTextChanged(new TextIncrementalEdit(new TextRange(0, 0), "x"));

		controller.HandleCaretMoved();
		controller.HandleDocumentReplaced();

		Assert.AreEqual(1, host.DetachCount);
	}

	[TestMethod]
	public void Constructor_InvalidArguments_Throw()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var hooks = new LinkedEditingControllerHooks
		{
			GetText = static () => string.Empty,
			GetCaretOffset = static () => 0,
			ApplyEdits = static _ => { },
		};

		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentException>(() =>
			new LinkedEditingController(documentUri: TestDocumentUris.Of(" "), provider, hooks, dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => new LinkedEditingController(DocumentUri, provider: null!, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new LinkedEditingController(DocumentUri, provider, hooks, dispatcher: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new LinkedEditingController(DocumentUri, provider, hooks: null!, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new LinkedEditingController(
				DocumentUri,
				provider,

				hooks: new LinkedEditingControllerHooks
				{
					GetText = null!,
					GetCaretOffset = hooks.GetCaretOffset,
					ApplyEdits = hooks.ApplyEdits,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new LinkedEditingController(
				DocumentUri,
				provider,

				hooks: new LinkedEditingControllerHooks
				{
					GetText = hooks.GetText,
					GetCaretOffset = null!,
					ApplyEdits = hooks.ApplyEdits,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new LinkedEditingController(
				DocumentUri,
				provider,

				hooks: new LinkedEditingControllerHooks
				{
					GetText = hooks.GetText,
					GetCaretOffset = hooks.GetCaretOffset,
					ApplyEdits = null!,
				},

				dispatcher
			)
		);

		Exception? offThreadFailure = null;

		var thread = new Thread(() =>
		{
			try
			{
				new LinkedEditingController(DocumentUri, provider, hooks, dispatcher).Dispose();
			}
			catch (Exception exception)
			{
				offThreadFailure = exception;
			}
		});

		thread.Start();
		thread.Join();

		Assert.IsInstanceOfType<InvalidOperationException>(offThreadFailure);
	}

	[TestMethod]
	public void Options_DefaultsAndValidation()
	{
		Assert.AreEqual(TimeSpan.FromMilliseconds(150.0), LinkedEditingControllerOptions.Default.DebounceDelay);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			LinkedEditingControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => LinkedEditingControllerOptions.Default with { DefaultWordPattern = null! });
		Assert.ThrowsExactly<ArgumentException>(() => LinkedEditingControllerOptions.Default with { DefaultWordPattern = "[unclosed" });

		Assert.AreEqual("[a-z]*", (LinkedEditingControllerOptions.Default with { DefaultWordPattern = "[a-z]*" }).DefaultWordPattern);
	}

	public TestContext TestContext { get; set; } = null!;

	// A controller whose answer for the caret inside the first name is linked, so the tests start from the three ranges.
	private static Host Linked(out LinkedEditingController controller)
	{
		var host = new Host { Caret = 2 };
		host.Provider.Answer = Names();

		controller = host.Create();
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		return host;
	}

	private sealed class PendingRequest(LinkedEditingRangeRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<LinkedEditingRanges?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal LinkedEditingRangeRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<LinkedEditingRanges?> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is used.
		internal void Complete(LinkedEditingRanges? ranges) => _answer.TrySetResult(ranges);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private sealed class ScriptedProvider : ILinkedEditingRangeProvider
	{
		internal List<PendingRequest> Requests { get; } = [];

		internal LinkedEditingRanges? Answer { get; set; }

		internal Exception? Failure { get; set; }

		internal bool Hold { get; set; }

		public Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(
			LinkedEditingRangeRequest request,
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
		private LinkedEditingController? _controller;

		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal ScriptedProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		internal int Caret { get; set; }

		internal List<IReadOnlyList<TextRange>> Shown { get; } = [];

		internal List<IReadOnlyList<TextIncrementalEdit>> Applied { get; } = [];

		internal Exception? ApplyFailure { get; set; }

		internal int DetachCount { get; private set; }

		internal LinkedEditingController Create()
		{
			var hooks = new LinkedEditingControllerHooks
			{
				GetText = () => Text,
				GetCaretOffset = () => Caret,
				ApplyEdits = Apply,
				ShowRanges = ranges => Shown.Add(ranges),
				Detach = () => DetachCount++,
			};

			_controller = new LinkedEditingController(
				DocumentUri,
				Provider,
				hooks,
				Dispatcher,

				options: LinkedEditingControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);

			return _controller;
		}

		// An editor tells the controller of the change and then of the caret, as the factory does after an update.
		internal void Type(LinkedEditingController controller, int offset, int removed, string inserted)
		{
			Text = string.Concat(Text.AsSpan(0, offset), inserted, Text.AsSpan(offset + removed));
			Caret = offset + inserted.Length;

			controller.HandleTextChanged(new TextIncrementalEdit(new TextRange(offset, removed), inserted));
			controller.HandleCaretMoved();
		}

		internal PendingRequest StartHeldRequest(LinkedEditingController controller)
		{
			int requestCount = Provider.Requests.Count;

			Provider.Hold = true;
			controller.HandleCaretMoved();
			Dispatcher.Advance(s_debounceDelay);

			Assert.HasCount(requestCount + 1, Provider.Requests);

			return Provider.Requests[^1];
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

		private void Apply(IReadOnlyList<TextIncrementalEdit> edits)
		{
			if (ApplyFailure is { } failure)
				throw failure;

			Applied.Add(edits);

			// The edits apply from the end, and each one reaches the controller as a change event, which it must ignore.
			foreach (TextIncrementalEdit edit in edits.OrderByDescending(edit => edit.Range.Offset))
			{
				Text = string.Concat(Text.AsSpan(0, edit.Range.Offset), edit.NewText, Text.AsSpan(edit.Range.EndOffset));
				_controller!.HandleTextChanged(edit);
			}
		}
	}
}

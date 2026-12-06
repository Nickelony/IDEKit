#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the commit of an item that a server completes in the resolved item: its edit with a caret,
/// the commit that waits for the resolve, and the command that runs after the edits.
/// </summary>
public sealed partial class CompletionItemAdapterTests
{
	public required TestContext TestContext { get; set; }

	private const string Method = "public void M()\r\n    {\r\n    }";

	[TestMethod]
	public void Complete_EditWithACaretOffset_CommitsTheWholeChangeAndPlacesTheCaretInsideIt()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\r\n    ov");
		editor.TextArea.Caret.Offset = 9;

		var data = new CompletionItemAdapter(
			new CompletionItem("ov") { InsertTextMode = CompletionInsertTextMode.AsIs, TextEdit = WholeLine(afterTheKeyword: 9) }
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 7, Length = 2 }, EventArgs.Empty);

		// The text keeps its own indentation, and the caret stands after the opening brace, 22 characters into it.
		Assert.AreEqual("x\r\n" + Method, editor.Text);
		Assert.AreEqual(3 + 22, editor.TextArea.Caret.Offset);
	}

	[TestMethod]
	public void Complete_EditAnsweredBeforeTheWordGrew_ReplacesTheTypedTextToo()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\r\n    ov");
		editor.TextArea.Caret.Offset = 9;

		// The server answered when the word was "o", so the edit ends one character before the caret.
		var data = new CompletionItemAdapter(
			new CompletionItem("ov") { InsertTextMode = CompletionInsertTextMode.AsIs, TextEdit = WholeLine(afterTheKeyword: 8) }
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 7, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("x\r\n" + Method, editor.Text);
		Assert.AreEqual(3 + 22, editor.TextArea.Caret.Offset);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWhoseResolveHasEnded_CommitsTheResolvedItem()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		var data = new CompletionItemAdapter(ListedWithResolve(Task.FromResult(Resolved("print()"))));

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("print()", editor.Text);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWithAPendingResolve_ReturnsAtOnceAndCommitsWhenTheResolveEnds()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

		var data = new CompletionItemAdapter(ListedWithResolve(gate.Task));

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("pr", editor.Text);

		gate.SetResult(Resolved("print()"));
		DispatcherTestHelpers.PumpUntil(() => editor.Text != "pr");

		Assert.AreEqual("print()", editor.Text);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWhoseResolveOutlastsTheTimeout_CommitsTheListedItemWhenTheTimeoutPasses()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		var clock = new FakeTimeProvider();
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

		var timeout = TimeSpan.FromMilliseconds(250.0);

		var data = new CompletionItemAdapter(item: ListedWithResolve(gate.Task), hooks: null, presentation: WithCommitTimeout(timeout), timeProvider: clock);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		clock.Advance(timeout - TimeSpan.FromMilliseconds(1.0));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("pr", editor.Text);

		clock.Advance(TimeSpan.FromMilliseconds(1.0));
		DispatcherTestHelpers.PumpUntil(() => editor.Text != "pr");

		Assert.AreEqual("print", editor.Text);

		// The resolve that ends after the commit changes nothing.
		gate.SetResult(Resolved("print()"));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("print", editor.Text);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWhoseResolveEndsInsideTheTimeout_CommitsTheResolvedItemAndLeavesNoTimer()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		var clock = new FakeTimeProvider();
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

		var timeout = TimeSpan.FromMilliseconds(250.0);

		var data = new CompletionItemAdapter(item: ListedWithResolve(gate.Task), hooks: null, presentation: WithCommitTimeout(timeout), timeProvider: clock);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		clock.Advance(TimeSpan.FromMilliseconds(100.0));
		gate.SetResult(Resolved("print()"));
		DispatcherTestHelpers.PumpUntil(() => editor.Text != "pr");

		Assert.AreEqual("print()", editor.Text);
		Assert.AreEqual(0, clock.ArmedTimerCount);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWithoutAnExplicitTimeout_WaitsForTheDefaultOfThePresentationOptions()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		var clock = new FakeTimeProvider();
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

		var data = new CompletionItemAdapter(item: ListedWithResolve(gate.Task), hooks: null, presentation: null, timeProvider: clock);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		clock.Advance(CompletionPresentationOptions.Default.CommitResolveTimeout);
		DispatcherTestHelpers.PumpUntil(() => editor.Text != "pr");

		Assert.AreEqual("print", editor.Text);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWithAZeroTimeout_CommitsTheListedItemAtOnce()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

		var data = new CompletionItemAdapter(item: ListedWithResolve(gate.Task), hooks: null, presentation: WithCommitTimeout(TimeSpan.Zero));

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("print", editor.Text);
	}

	[TestMethod]
	public void Constructor_PresentationWithANegativeCommitResolveTimeout_IsRejectedByThePresentation()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WithCommitTimeout(TimeSpan.FromMilliseconds(-1.0)));
	}

	[TestMethod]
	public void Complete_AnAdapterThatAHostBuilds_TakesTheCommitTimeoutAndTheKindFromOnePresentation()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		var clock = new FakeTimeProvider();
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);
		var timeout = TimeSpan.FromMilliseconds(400.0);

		var listed = new CompletionItem("print")
		{
			InsertText = "print",
			Kind = CompletionItemKind.Function,
			ResolveBeforeCommit = true,
			ResolveCallbackAsync = _ => gate.Task,
		};

		var presentation = new CompletionPresentationOptions { CommitResolveTimeout = timeout, ShowKind = true };
		var data = new CompletionItemAdapter(listed, presentation, hooks: null, timeProvider: clock);

		// The kind row comes from the ShowKind of the presentation.
		Assert.AreEqual("function", ((TextBlock)((Grid)data.Content).Children[1]).Text);

		// And the wait for the resolve comes from its CommitResolveTimeout.
		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		clock.Advance(timeout - TimeSpan.FromMilliseconds(1.0));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("pr", editor.Text);

		clock.Advance(TimeSpan.FromMilliseconds(1.0));
		DispatcherTestHelpers.PumpUntil(() => editor.Text != "pr");

		Assert.AreEqual("print", editor.Text);
	}

	[TestMethod]
	public void Complete_AnAdapterWithoutAPresentation_KeepsTheKindOutOfTheRow()
	{
		var data = new CompletionItemAdapter(new CompletionItem("slot") { Kind = CompletionItemKind.EnumMember }, hooks: null, presentation: null);

		Assert.AreEqual("slot", data.Content);
	}

	private static CompletionPresentationOptions WithCommitTimeout(TimeSpan timeout) =>
		CompletionPresentationOptions.Default with { CommitResolveTimeout = timeout };

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWhoseCaretLeftTheWord_CommitsNothing()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr + tail");
		editor.TextArea.Caret.Offset = 2;

		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);
		var data = new CompletionItemAdapter(ListedWithResolve(gate.Task));

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		editor.TextArea.Caret.Offset = 9;
		gate.SetResult(Resolved("print()"));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("pr + tail", editor.Text);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWhoseResolveEndsAfterThePresenterWasDisposed_CommitsNothing()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);
		bool isPresenterDisposed = false;

		var data = new CompletionItemAdapter(
			item: ListedWithResolve(gate.Task),
			hooks: null,
			presentation: null,
			timeProvider: TimeProvider.System,
			isPresenterDisposed: () => isPresenterDisposed
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		isPresenterDisposed = true;
		gate.SetResult(Resolved("print()"));
		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100.0));

		Assert.AreEqual("pr", editor.Text);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemWhoseResolveFails_CommitsTheListedItem()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		var data = new CompletionItemAdapter(
			ListedWithResolve(Task.FromException<CompletionItem>(new InvalidOperationException("The server fell over.")))
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("print", editor.Text);
	}

	[TestMethod]
	public void Complete_ResolveBeforeCommitItemByATypedCharacter_CommitsTheListedItemWithoutWaiting()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var gate = new TaskCompletionSource<CompletionItem>(TaskCreationOptions.RunContinuationsAsynchronously);

		var data = new CompletionItemAdapter(ListedWithResolve(gate.Task));

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, TypedCharacter(editor, "("));

		Assert.AreEqual("print", editor.Text);
	}

	[TestMethod]
	public void Complete_ItemWithoutTheFlag_CommitsAsListedWithoutAskingTheResolve()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		int asked = 0;

		var data = new CompletionItemAdapter(
			new CompletionItem("print")
			{
				ResolveCallbackAsync = _ =>
				{
					asked++;
					return Task.FromResult(Resolved("print()"));
				},
			}
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("print", editor.Text);
		Assert.AreEqual(0, asked);
	}

	[TestMethod]
	public async Task ResolveAsync_CalledTwiceOrByTheCommit_AsksTheServerOnce()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		int asked = 0;

		var data = new CompletionItemAdapter(
			ListedWithResolve(() =>
			{
				asked++;
				return Task.FromResult(Resolved("print()"));
			})
		);

		CompletionItem first = await data.ResolveAsync(TestContext.CancellationToken);
		CompletionItem second = await data.ResolveAsync(TestContext.CancellationToken);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreSame(first, second);
		Assert.AreEqual(1, asked);
		Assert.AreEqual("print()", editor.Text);
	}

	[TestMethod]
	public void Complete_CommittedItemWithACommand_HandsTheCommandToTheHookAfterTheEdit()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		var command = new CodeActionCommand("Hint", "server.hint", ["x"]);
		var received = new List<(CodeActionCommand Command, string Text, CancellationToken Token)>();

		var data = new CompletionItemAdapter(
			new CompletionItem("print") { Command = command },

			hooks: new CompletionItemAdapterHooks
			{
				TryRunCommandAsync = (received_, token) =>
				{
					received.Add((received_, editor.Text, token));
					return Task.FromResult(true);
				},
			}
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		(CodeActionCommand Command, string Text, CancellationToken Token) run = Assert.ContainsSingle(received);

		Assert.AreEqual((command, "print"), (run.Command, run.Text));

		// An adapter that a host builds has no presenter to end with, so its command cannot be canceled.
		Assert.IsFalse(run.Token.CanBeCanceled);
	}

	[TestMethod]
	public void Complete_CommandWhoseHookFaults_DoesNotFailTheCommitAndLogsTheFault()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var logger = new RecordingLogger();

		var data = new CompletionItemAdapter(
			new CompletionItem("print") { Command = new CodeActionCommand("Hint", "server.hint") },
			presentation: null,
			hooks: new CompletionItemAdapterHooks
			{
				TryRunCommandAsync = (_, _) => Task.FromException<bool>(new InvalidOperationException("The command failed.")),
			},
			logger
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("print", editor.Text);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries);

		Assert.AreEqual(1005, entry.EventId.Id);
		Assert.AreEqual("CompletionCommandFailed", entry.EventId.Name);
		Assert.AreEqual("The command failed.", entry.ExceptionMessage);
	}

	[TestMethod]
	public void Complete_CommandWhoseHookThrowsBeforeItReturnsATask_DoesNotFailTheCommitAndLogsTheFault()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var logger = new RecordingLogger();

		var data = new CompletionItemAdapter(
			new CompletionItem("print") { Command = new CodeActionCommand("Hint", "server.hint") },
			presentation: null,
			hooks: new CompletionItemAdapterHooks { TryRunCommandAsync = (_, _) => throw new InvalidOperationException("The hook threw.") },
			logger
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("print", editor.Text);
		Assert.AreEqual(1005, Assert.ContainsSingle(logger.Entries).EventId.Id);
	}

	[TestMethod]
	public void Complete_CommandThatTheHookAnswersFalseFor_IsLoggedAsAWarningWithTheCommandAndTheItem()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var logger = new RecordingLogger();

		var data = new CompletionItemAdapter(
			new CompletionItem("print") { Command = new CodeActionCommand("Hint", "server.hint") },
			presentation: null,
			hooks: new CompletionItemAdapterHooks { TryRunCommandAsync = static (_, _) => Task.FromResult(false) },
			logger
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);
		DispatcherTestHelpers.PumpUntilIdle();

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries);

		Assert.AreEqual(1004, entry.EventId.Id);
		Assert.AreEqual("CompletionCommandNotRun", entry.EventId.Name);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("server.hint", entry.Message);
		Assert.Contains("print", entry.Message);
	}

	[TestMethod]
	public void Complete_CommandThatTheHookRanOrThatThePresenterCanceled_LogsNothing()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");
		var logger = new RecordingLogger();

		var item = new CompletionItem("print") { Command = new CodeActionCommand("Hint", "server.hint") };

		new CompletionItemAdapter(
			item,
			presentation: null,
			hooks: new CompletionItemAdapterHooks { TryRunCommandAsync = static (_, _) => Task.FromResult(true) },
			logger
		).Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		using var disposal = new CancellationTokenSource();
		var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		CancellationToken received = default;

		TextEditor second = CompletionTestHelpers.CreateEditor("pr");

		// The presenter hands its disposal token to the adapters it creates, so a hook that observes the token ends with its cancellation.
		new CompletionItemAdapter(
			item,
			presentation: null,
			hooks: new CompletionItemAdapterHooks
			{
				TryRunCommandAsync = async (_, token) =>
				{
					received = token;
					return await pending.Task.WaitAsync(token);
				},
			},
			timeProvider: TimeProvider.System,
			isPresenterDisposed: null,
			logger,
			cancellationToken: disposal.Token
		).Complete(second.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual(disposal.Token, received);

		disposal.Cancel();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void Complete_CommandWithoutAHook_RunsNothing()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("pr");

		new CompletionItemAdapter(new CompletionItem("print") { Command = new CodeActionCommand("Hint", "server.hint") }).Complete(
			editor.TextArea,
			new TextSegment { StartOffset = 0, Length = 2 },
			EventArgs.Empty
		);

		Assert.AreEqual("print", editor.Text);
	}

	// The edit of the whole line "    ov" from offset 3, answered when its keyword ended at the given offset.
	private static CompletionTextEdit WholeLine(int afterTheKeyword) =>
		new(TextRange.FromBounds(3, afterTheKeyword), newText: Method) { CaretOffsetInNewText = 22 };

	// The item as listed: the word "pr" stays "print" until the resolve supplies the whole change.
	private static CompletionItem ListedWithResolve(Task<CompletionItem> resolution) => ListedWithResolve(() => resolution);

	private static CompletionItem ListedWithResolve(Func<Task<CompletionItem>> resolve)
	{
		return new CompletionItem("print")
		{
			InsertText = "print",
			ResolveBeforeCommit = true,
			ResolveCallbackAsync = _ => resolve(),
		};
	}

	private static CompletionItem Resolved(string text) =>
		new("print") { InsertText = text, TextEdit = new CompletionTextEdit(new TextRange(0, 2), newText: text) };

	private static EventArgs TypedCharacter(TextEditor editor, string text)
	{
#if AVALONIA
		return new TextInputEventArgs { Text = text };
#else
		return new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, editor.TextArea, text));
#endif // AVALONIA
	}
}

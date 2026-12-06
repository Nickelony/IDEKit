using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Verifies that the controller asks the provider for the quick fixes of a diagnostic away from the caret
/// with the diagnostic in the request, publishes what the provider answers through its code-action controller,
/// and drops it when a newer diagnostic or an edit supersedes it.
/// </summary>
[TestClass]
public sealed class DiagnosticQuickFixControllerTests
{
	private const string Text = "one\ntwo\nthree";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of("quick-fix.lua");

	private static readonly Diagnostic s_second = new(DiagnosticSeverity.Warning, "Second line", new TextRange(4, 3)) { Code = "W1" };

	private static readonly Diagnostic s_third = new(DiagnosticSeverity.Error, "Third line", new TextRange(8, 5)) { Code = "E1" };

	private static readonly WorkspaceEdit s_edit = new([
		new TextDocumentEdit(s_documentUri, [new TextEdit(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 3)), "")]),
	]);

	[TestMethod]
	public void RequestAsync_DiagnosticAwayFromTheCaret_AsksForTheQuickFixesOfItsRangeWithTheDiagnosticInTheRequest()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		using DiagnosticQuickFixController controller = host.CreateController();

		bool found = host.Run(controller.RequestAsync(s_second));

		CodeActionRequest request = host.Requests.Single();

		Assert.IsTrue(found);
		Assert.AreEqual(s_documentUri, request.DocumentUri);
		Assert.AreEqual(Text, request.DocumentText);
		Assert.AreEqual(new TextRange(4, 3), request.Range);
		Assert.AreSequenceEqual([s_second], [.. request.Diagnostics!]);
		Assert.AreSequenceEqual(["quickfix"], [.. request.Only!]);
		Assert.AreEqual(CodeActionTriggerKind.Invoked, request.TriggerKind);
		Assert.AreEqual("Remove it", controller.Controller.Actions.Single().Title);
		Assert.AreSequenceEqual([2], [.. controller.Controller.GetMarkedLineNumbers()]);
	}

	[TestMethod]
	public void RequestAsync_ProviderAnswersNothing_ReturnsFalseAndPublishesNothing()
	{
		using var host = new QuickFixHost();
		using DiagnosticQuickFixController controller = host.CreateController();

		Assert.IsFalse(host.Run(controller.RequestAsync(s_second)));
		Assert.IsFalse(controller.Controller.HasActions);
		Assert.IsEmpty(controller.Controller.GetMarkedLineNumbers());
	}

	[TestMethod]
	public void RequestAsync_FailingProvider_ReturnsFalseAndContainsTheFailure()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => throw new InvalidOperationException("The server went away.") };
		using DiagnosticQuickFixController controller = host.CreateController();

		Assert.IsFalse(host.Run(controller.RequestAsync(s_second)));
		Assert.IsFalse(controller.Controller.HasActions);
	}

	[TestMethod]
	public void RequestAsync_DiagnosticThatReachesPastTheText_AsksNothingAndReturnsFalse()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		using DiagnosticQuickFixController controller = host.CreateController();

		var stale = new Diagnostic(DiagnosticSeverity.Warning, "Past the end", new TextRange(10, 8));

		Assert.IsFalse(host.Run(controller.RequestAsync(stale)));
		Assert.IsEmpty(host.Requests);
	}

	[TestMethod]
	public void RequestAsync_NewerDiagnosticWhileTheProviderWorks_SupersedesTheOlderOne()
	{
		using var host = new QuickFixHost();
		using DiagnosticQuickFixController controller = host.CreateController();

		var firstAnswer = new TaskCompletionSource<IReadOnlyList<CodeAction>>();

		host.Answer = (request, _) => request.Range.Offset == 4 ? firstAnswer.Task : OneFix("Fix the third line");

		Task<bool> first = controller.RequestAsync(s_second);
		bool second = host.Run(controller.RequestAsync(s_third));

		firstAnswer.SetResult([new CodeAction("Fix the second line", kind: "quickfix")]);

		Assert.IsFalse(host.Run(first));
		Assert.IsTrue(second);
		Assert.AreEqual("Fix the third line", controller.Controller.Actions.Single().Title);
		Assert.AreSequenceEqual([3], [.. controller.Controller.GetMarkedLineNumbers()]);
	}

	[TestMethod]
	public void RequestAsync_SameDiagnosticAgain_AsksAgainAndStillPublishes()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		using DiagnosticQuickFixController controller = host.CreateController();

		Assert.IsTrue(host.Run(controller.RequestAsync(s_second)));
		Assert.IsTrue(host.Run(controller.RequestAsync(new Diagnostic(s_second.Severity, s_second.Message, s_second.Range) { Code = "W1" })));

		Assert.HasCount(2, host.Requests);
		Assert.IsTrue(controller.Controller.HasActions);
	}

	[TestMethod]
	public void RequestAsync_TextEditedWhileTheProviderWorks_ReturnsFalseAndPublishesNothing()
	{
		using var host = new QuickFixHost();
		using DiagnosticQuickFixController controller = host.CreateController();

		var answer = new TaskCompletionSource<IReadOnlyList<CodeAction>>();

		host.Answer = (_, _) => answer.Task;

		Task<bool> request = controller.RequestAsync(s_second);

		host.Editor.Edit(0, 0, "zero ");
		answer.SetResult([new CodeAction("Remove it", kind: "quickfix")]);

		Assert.IsFalse(host.Run(request));
		Assert.IsFalse(controller.Controller.HasActions);
	}

	[TestMethod]
	public void RequestAsync_TokenCanceledBeforeTheCall_CancelsTheTaskAndPinsNothing()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		using DiagnosticQuickFixController controller = host.CreateController();

		Task<bool> request = controller.RequestAsync(s_second, new CancellationToken(canceled: true));

		Assert.IsTrue(request.IsCanceled);
		Assert.IsEmpty(host.Requests);
		Assert.IsFalse(controller.Controller.HasActions);
	}

	[TestMethod]
	public void RequestAsync_TokenCanceledWhileTheProviderWorks_CancelsTheTaskAndPublishesNothing()
	{
		using var host = new QuickFixHost();
		using DiagnosticQuickFixController controller = host.CreateController();
		using var source = new CancellationTokenSource();

		var answer = new TaskCompletionSource<IReadOnlyList<CodeAction>>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.Answer = (_, _) => answer.Task;

		Task<bool> request = controller.RequestAsync(s_second, source.Token);

		host.Dispatcher.PumpUntil(() => host.Requests.Count == 1);
		source.Cancel();

		// A provider that ignores the token answers anyway, and the canceled request publishes nothing.
		answer.SetResult([new CodeAction("Remove it", kind: "quickfix")]);
		host.Dispatcher.PumpUntil(() => request.IsCompleted);

		Assert.IsTrue(request.IsCanceled);
		Assert.IsFalse(controller.Controller.HasActions);
	}

	[TestMethod]
	public void RequestAsync_SupersededByANewerDiagnosticWhileTheTokenIsLive_ReturnsFalse()
	{
		using var host = new QuickFixHost();
		using DiagnosticQuickFixController controller = host.CreateController();
		using var source = new CancellationTokenSource();

		var first = new TaskCompletionSource<IReadOnlyList<CodeAction>>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.Answer = (request, _) => request.Range.Offset == s_second.Range.Offset ? first.Task : OneFix("Add it");

		Task<bool> older = controller.RequestAsync(s_second, source.Token);

		host.Dispatcher.PumpUntil(() => host.Requests.Count == 1);

		Assert.IsTrue(host.Run(controller.RequestAsync(s_third)));

		first.SetResult([new CodeAction("Remove it", kind: "quickfix")]);

		Assert.IsFalse(host.Run(older));
		Assert.AreEqual("Add it", controller.Controller.Actions.Single().Title);
	}

	[TestMethod]
	public void RequestAsync_NullDiagnostic_FaultsTheTaskWithArgumentNullException()
	{
		using var host = new QuickFixHost();
		using DiagnosticQuickFixController controller = host.CreateController();

		Assert.ThrowsExactly<ArgumentNullException>(() => host.Run(controller.RequestAsync(null!)));
	}

	[TestMethod]
	public void RequestAsync_AfterDisposal_ReturnsFalseAndAsksNothing()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		DiagnosticQuickFixController controller = host.CreateController();

		controller.Dispose();
		controller.Dispose();

		Assert.IsFalse(host.Run(controller.RequestAsync(s_second)));
		Assert.IsEmpty(host.Requests);
	}

	[TestMethod]
	public void Controller_PublishedActionAfterAnEdit_IsStaleAndRunsNothing()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		using DiagnosticQuickFixController controller = host.CreateController();

		Assert.IsTrue(host.Run(controller.RequestAsync(s_second)));

		host.Editor.Edit(0, 0, "zero ");

		// The edit unpinned the diagnostic and cleared what it published, so the action that was offered for the older text has nothing to run for.
		CodeActionRunOutcome outcome = host.Run(controller.Controller.RunAsync(new CodeAction("Remove it", kind: "quickfix")));

		Assert.AreEqual(CodeActionRunOutcome.Stale, outcome);
		Assert.IsEmpty(host.Applied);
		Assert.IsFalse(controller.Controller.HasActions);
	}

	[TestMethod]
	public void Controller_PublishedAction_RunsTheApplyEditHookWithIt()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		using DiagnosticQuickFixController controller = host.CreateController();

		Assert.IsTrue(host.Run(controller.RequestAsync(s_second)));

		CodeActionRunOutcome outcome = host.Run(controller.Controller.RunAsync(controller.Controller.Actions[0]));

		Assert.AreEqual(CodeActionRunOutcome.Completed, outcome);
		Assert.AreSame(s_edit, host.Applied.Single());
	}

	[TestMethod]
	public void Controller_DocumentReplaced_ClearsThePublishedActions()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		using DiagnosticQuickFixController controller = host.CreateController();

		Assert.IsTrue(host.Run(controller.RequestAsync(s_second)));

		host.Editor.ReplaceDocument("other\ntext");
		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(500.0));

		Assert.IsFalse(controller.Controller.HasActions);
	}

	[TestMethod]
	public void Dispose_StopsTheControllerAndTheSourceListeningToTheEditor()
	{
		using var host = new QuickFixHost { Answer = static (_, _) => OneFix("Remove it") };
		DiagnosticQuickFixController controller = host.CreateController();

		Assert.IsTrue(host.Run(controller.RequestAsync(s_second)));

		controller.Dispose();

		Assert.IsFalse(controller.Controller.HasActions);

		// An edit after the disposal reaches a source that stopped listening, so it raises nothing and throws nothing.
		host.Editor.Edit(0, 0, "zero ");
	}

	private static Task<IReadOnlyList<CodeAction>> OneFix(string title) =>
		Task.FromResult<IReadOnlyList<CodeAction>>([new CodeAction(title, s_edit, kind: "quickfix")]);

	/// <summary>
	/// The editor, the dispatcher and the provider a controller under test runs over, which records the requests
	/// and the executed actions.
	/// </summary>
	private sealed class QuickFixHost : IDisposable, ICodeActionProvider
	{
		internal QuickFixHost()
		{
			Dispatcher = new FakePumpedDispatcher(installSynchronizationContext: true);
			Editor = new FakeBufferCodeEditor(Text);
		}

		internal FakePumpedDispatcher Dispatcher { get; }

		internal FakeBufferCodeEditor Editor { get; }

		internal List<CodeActionRequest> Requests { get; } = [];

		internal List<WorkspaceEdit> Applied { get; } = [];

		internal Func<CodeActionRequest, CancellationToken, Task<IReadOnlyList<CodeAction>>> Answer { get; set; } =
			static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([]);

		public async Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);
			return await Answer(request, cancellationToken).ConfigureAwait(true);
		}

		internal DiagnosticQuickFixController CreateController()
		{
			return new DiagnosticQuickFixController(
				Editor,
				documentUri: s_documentUri,
				provider: this,

				applyEditAsync: (edit, _) =>
				{
					Applied.Add(edit);
					return Task.FromResult(true);
				},

				Dispatcher,
				logger: null
			);
		}

		internal T Run<T>(Task<T> task)
		{
			Dispatcher.PumpUntil(() => task.IsCompleted);
			return task.GetAwaiter().GetResult();
		}

		public void Dispose() => Dispatcher.Dispose();
	}
}

using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers what the find bar does with the application around it: the scopes it lists (the block around the caret, the selection, the document,
/// the open documents and the project), the steps that leave a document, the lists of results, the replacement past one document, the history of
/// the boxes, and the state that one bar hands to the next.
/// </summary>
[STATestClass]
public sealed class FindBarHostTests
{
	private const string Sections = "[Level]\nfoo one\nfoo two\n[Options]\nfoo three\nbar\n";

	private sealed class FakeHost(params FindScopeKind[] supported) : IFindHost
	{
		public FindBlock? Block { get; set; }

		public bool StepResult { get; set; }

		// A step that has not ended yet, as a host that is still opening the next document has.
		public Task<bool>? PendingStep { get; set; }

		public int ReplaceResult { get; set; } = 7;

		public List<(FindScopeKind Kind, FindBarState State, bool Forward)> Steps { get; } = [];

		public List<(FindScopeKind Kind, FindBarState State, TextRange? Range)> FindAlls { get; } = [];

		public List<(FindScopeKind Kind, FindBarState State)> ReplaceAlls { get; } = [];

		// The token of each call of the host, in the order of the calls, so a test can tell what cancels it.
		public List<CancellationToken> Tokens { get; } = [];

		// A step that ends only when its token is canceled, as a host that waits for the user does.
		public bool WaitsForCancellation { get; set; }

		public bool Supports(FindScopeKind kind) => supported.Contains(kind);

		public FindBlock? GetBlock(int offset) => Block is { } block && offset >= block.Range.Offset && offset <= block.Range.EndOffset ? block : null;

		public Task<bool> TryContinueInOtherDocumentAsync(FindScopeKind kind, FindBarState state, bool forward, CancellationToken cancellationToken)
		{
			Steps.Add((kind, state, forward));
			Tokens.Add(cancellationToken);

			if (WaitsForCancellation)
				return WaitForCancellationAsync(cancellationToken);

			return PendingStep ?? Task.FromResult(StepResult);
		}

		// The task ends inside the Cancel call, on the thread that cancels, so the continuation of the bar never lands on a pool thread.
		private static Task<bool> WaitForCancellationAsync(CancellationToken cancellationToken)
		{
			var completion = new TaskCompletionSource<bool>();

			_ = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));

			return completion.Task;
		}

		public Task FindAllAsync(FindScopeKind kind, FindBarState state, TextRange? range, CancellationToken cancellationToken)
		{
			FindAlls.Add((kind, state, range));
			Tokens.Add(cancellationToken);

			return Task.CompletedTask;
		}

		public Task<int> ReplaceAllAsync(FindScopeKind kind, FindBarState state, CancellationToken cancellationToken)
		{
			ReplaceAlls.Add((kind, state));
			Tokens.Add(cancellationToken);

			return Task.FromResult(ReplaceResult);
		}
	}

	private static FindBlock Options(string text) => new("Options", new TextRange(text.IndexOf("[Options]", StringComparison.Ordinal), text.Length - text.IndexOf("[Options]", StringComparison.Ordinal)));

	private static FindBlock Level(string text) => new("Level", new TextRange(0, text.IndexOf("[Options]", StringComparison.Ordinal)));

	[TestMethod]
	public void ScopeItems_WithoutAHost_ListTheDocumentAndTheSelectionOfSeveralLines()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			Assert.AreSequenceEqual(["Current document"], bar.ScopeItems.Select(static option => option.Label));

			editor.Select(0, 12);

			Assert.AreSequenceEqual(
				[FindScopeKind.Selection, FindScopeKind.CurrentDocument],
				bar.ScopeItems.Select(static option => option.Kind)
			);

			editor.Select(1, 3);

			Assert.AreSequenceEqual([FindScopeKind.CurrentDocument], bar.ScopeItems.Select(static option => option.Kind), "One line is no selection scope.");
		}
	}

	[TestMethod]
	public void ScopeItems_WhenTheDocumentIsSwappedForAShorterOne_RefreshWithoutThrowing()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			editor.Select(Sections.IndexOf("foo three", StringComparison.Ordinal), "foo three\nbar".Length);

			Assert.Contains(FindScopeKind.Selection, bar.ScopeItems.Select(static option => option.Kind));

			// The caret change of the swap reaches the bar while the selection still lies past the end of the new text.
			editor.Document = new TextDocument("ab");

			Assert.AreSequenceEqual([FindScopeKind.CurrentDocument], bar.ScopeItems.Select(static option => option.Kind));
		}
	}

	[TestMethod]
	public void ScopeItems_WithAHost_ListTheBlockByNameAndTheScopesPastTheDocument()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments, FindScopeKind.Project) { Block = Level(Sections) };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			editor.CaretOffset = 3;

			bar.Open(showReplace: false);

			Assert.AreSequenceEqual(
				["Current block (Level)", "Current document", "All open documents", "Current project"],
				bar.ScopeItems.Select(static option => option.Label)
			);

			Assert.AreSequenceEqual(
				[FindScopeKind.CurrentBlock, FindScopeKind.CurrentDocument, FindScopeKind.OpenDocuments, FindScopeKind.Project],
				bar.ScopeItems.Select(static option => option.Kind)
			);
		}
	}

	[TestMethod]
	public void ScopeItems_TheBlockEntryIsHiddenWhereNoBlockSurroundsTheCaret_AndFollowsTheCaretBetweenBlocks()
	{
		TextEditor editor = TestHost.CreateEditor("before\n" + Sections);
		var host = new FakeHost { Block = Options("before\n" + Sections) };
		var bar = new FindBar(editor) { Host = host };
		int raised = 0;

		bar.ScopeItemsChanged += (_, _) => raised++;

		using (TestHost.Realize(bar))
		{
			editor.CaretOffset = 1;

			bar.Open(showReplace: false);

			Assert.DoesNotContain(FindScopeKind.CurrentBlock, bar.ScopeItems.Select(static option => option.Kind));

			raised = 0;
			editor.CaretOffset = editor.Document.Text.IndexOf("foo three", StringComparison.Ordinal);

			Assert.AreEqual("Current block (Options)", bar.ScopeItems[0].Label);
			Assert.IsGreaterThan(0, raised, "A change of the entries is reported.");
		}
	}

	[TestMethod]
	public void ScopeItems_WithAHostThatOffersNeitherScope_LeaveThemOut()
	{
		var bar = new FindBar(TestHost.CreateEditor(Sections)) { Host = new FakeHost(FindScopeKind.OpenDocuments) };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			Assert.AreSequenceEqual(
				[FindScopeKind.CurrentDocument, FindScopeKind.OpenDocuments],
				bar.ScopeItems.Select(static option => option.Kind)
			);
		}
	}

	[TestMethod]
	public void Scope_TheBlock_LimitsTheMatchesToItAndFollowsEditsInFrontOfIt()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor) { Host = new FakeHost { Block = Options(Sections) } };

		using (TestHost.Realize(bar))
		{
			editor.CaretOffset = Sections.IndexOf("foo three", StringComparison.Ordinal);

			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");

			Assert.HasCount(3, bar.Controller.Matches);

			bar.Scope = FindScopeKind.CurrentBlock;

			Assert.AreEqual(FindScopeKind.CurrentBlock, bar.Scope);
			Assert.HasCount(1, bar.Controller.Matches);

			editor.Document.Insert(0, "foo foo\n");
			bar.ReplaceText = "X";

			Assert.AreEqual(1, bar.ReplaceAll(), "Only the block is replaced.");
			Assert.AreEqual("foo foo\n[Level]\nfoo one\nfoo two\n[Options]\nX three\nbar\n", editor.Document.Text);
		}
	}

	[TestMethod]
	public void Scope_ABlockThatTheHostDoesNotKnow_ChoosesTheDocument()
	{
		var bar = new FindBar(TestHost.CreateEditor(Sections)) { Host = new FakeHost() };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			bar.Scope = FindScopeKind.CurrentBlock;
			Assert.AreEqual(FindScopeKind.CurrentDocument, bar.Scope);

			bar.Scope = FindScopeKind.Project;
			Assert.AreEqual(FindScopeKind.CurrentDocument, bar.Scope, "A scope the host does not offer is not chosen.");
		}
	}

	[TestMethod]
	public void Scope_TheSelection_LimitsTheMatchesToTheSelectedLines()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");

			editor.Select(Sections.IndexOf("foo one", StringComparison.Ordinal), "foo one\nfoo two".Length);

			bar.Scope = FindScopeKind.Selection;

			Assert.AreEqual(FindScopeKind.Selection, bar.Scope);
			Assert.IsTrue(bar.LimitsToSelection);
			Assert.HasCount(2, bar.Controller.Matches);

			bar.Scope = FindScopeKind.CurrentDocument;

			Assert.IsFalse(bar.LimitsToSelection);
			Assert.HasCount(3, bar.Controller.Matches);
		}
	}

	[TestMethod]
	public void Open_AfterClose_StartsOnTheDocumentAndNotOnTheScopeOfTheLastSearch()
	{
		var host = new FakeHost(FindScopeKind.OpenDocuments) { Block = Level(Sections) };
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			bar.Scope = FindScopeKind.OpenDocuments;
			Assert.AreEqual(FindScopeKind.OpenDocuments, bar.Scope);

			bar.Close();
			bar.Open(showReplace: false);

			Assert.AreEqual(FindScopeKind.CurrentDocument, bar.Scope);
		}
	}

	[TestMethod]
	public void Open_WithSeveralLinesSelected_StartsOnTheSelection()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			editor.Select(0, 16);

			bar.Open(showReplace: false);

			Assert.AreEqual(FindScopeKind.Selection, bar.Scope);
		}
	}

	[TestMethod]
	public void Open_WhereWordSeedingIsOn_TakesTheWordAtTheCaret_AndOtherwiseLeavesTheQuery()
	{
		TextEditor editor = TestHost.CreateEditor("alpha beta_2 gamma");
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			editor.CaretOffset = 9;

			bar.Open(showReplace: false);

			Assert.AreEqual(string.Empty, bar.Query.Text, "The seeding is off by default.");

			bar.Close();

			bar.SeedFromWordAtCaret = true;
			bar.Open(showReplace: false);

			Assert.AreEqual("beta_2", bar.Query.Text);
		}
	}

	[TestMethod]
	public void TheSyncMembers_WithAScopeThatSpansDocuments_ActInTheDocumentAndNeverAskTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { StepResult = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "baz";
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.Select(editor.Text.LastIndexOf("foo", StringComparison.Ordinal), 3);

			Assert.IsTrue(bar.FindNext(), "The step past the last match wraps in this document.");
			Assert.AreEqual(0, host.Steps.Count);

			Assert.AreEqual(3, bar.ReplaceAll(), "ReplaceAll replaces the matches of this document only.");
			Assert.AreEqual(0, host.ReplaceAlls.Count);
			Assert.AreEqual(Sections.Replace("foo", "baz", StringComparison.Ordinal), editor.Text);
		}
	}

	[TestMethod]
	public async Task TheReplaceMembers_WhileTheBarIsClosed_DoNothingAndReturnFalseOrZero()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "baz";

			Assert.IsFalse(bar.IsOpen);
			Assert.IsFalse(bar.ReplaceCurrent());
			Assert.AreEqual(0, bar.ReplaceAll());
			Assert.IsFalse(await bar.ReplaceCurrentAsync());
			Assert.AreEqual(0, await bar.ReplaceAllAsync());
			Assert.AreEqual(Sections, editor.Text);
			Assert.IsFalse(bar.IsOpen, "The replace members do not show the bar, as the find members do.");
		}

		// The bar keeps a scope that spans documents while it is closed, and the call then stays out of the step into the next document.
		editor = TestHost.CreateEditor(Sections);

		var host = new FakeHost(FindScopeKind.OpenDocuments) { StepResult = true };

		bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Scope = FindScopeKind.OpenDocuments;
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "baz";

			Assert.IsFalse(bar.IsOpen);
			Assert.AreEqual(FindScopeKind.OpenDocuments, bar.Scope);
			Assert.IsFalse(await bar.ReplaceCurrentAsync());
			Assert.IsFalse(bar.IsOpen, "A scope that spans documents does not make the call show the bar.");
			Assert.IsEmpty(host.Steps, "The call never asks the host for the next document.");
			Assert.IsEmpty(host.ReplaceAlls);
			Assert.AreEqual(Sections, editor.Text);
		}
	}

	[TestMethod]
	public async Task FindNextAsync_WhereAMatchFollowsInTheDocument_NeverAsksTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments);
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.CaretOffset = 0;

			Assert.IsTrue(await bar.FindNextAsync());
			Assert.IsEmpty(host.Steps);
			Assert.AreEqual(Sections.IndexOf("foo two", StringComparison.Ordinal), editor.SelectionStart, "The first match was selected by the query, and the step moves on.");
		}
	}

	[TestMethod]
	public async Task FindNextAsync_PastTheLastMatchOfTheDocument_LeavesForTheNextDocumentOfTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { StepResult = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			int last = Sections.LastIndexOf("foo", StringComparison.Ordinal);

			editor.Select(last, 3);

			Assert.IsTrue(await bar.FindNextAsync());

			(FindScopeKind kind, FindBarState state, bool forward) = host.Steps.Single();

			Assert.AreEqual(FindScopeKind.OpenDocuments, kind);
			Assert.IsTrue(forward);
			Assert.AreEqual(new FindQuery("foo"), state.Query);
			Assert.AreEqual(last, editor.SelectionStart, "The selection stays where the host takes over.");
		}
	}

	[TestMethod]
	public async Task FindNextAsync_WhileTheHostStillOpensTheNextDocument_LeavesTheHostAndTheSelectionAlone()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var pending = new TaskCompletionSource<bool>();
		var host = new FakeHost(FindScopeKind.OpenDocuments) { PendingStep = pending.Task };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "x";
			bar.Scope = FindScopeKind.OpenDocuments;

			int last = Sections.LastIndexOf("foo", StringComparison.Ordinal);

			editor.Select(last, 3);

			Task<bool> running = bar.FindNextAsync();

			Task<bool> next = bar.FindNextAsync();
			Task<bool> previous = bar.FindPreviousAsync();
			Task<bool> replaceCurrent = bar.ReplaceCurrentAsync();
			Task<int> replaceAll = bar.ReplaceAllAsync();
			Task findAll = bar.FindAllAsync();

			Assert.IsFalse(running.IsCompleted);
			Assert.IsTrue(
				next.IsCompleted && previous.IsCompleted && replaceCurrent.IsCompleted && replaceAll.IsCompleted && findAll.IsCompleted,
				"A call while the host runs returns at once."
			);

			Assert.IsFalse(await next);
			Assert.IsFalse(await previous);
			Assert.IsFalse(await replaceCurrent);
			Assert.AreEqual(0, await replaceAll);

			Assert.HasCount(1, host.Steps);
			Assert.IsEmpty(host.FindAlls);
			Assert.IsEmpty(host.ReplaceAlls);
			Assert.AreEqual(last, editor.SelectionStart, "A step while the host runs leaves the selection of the document that the user is leaving.");
			Assert.AreEqual(Sections, editor.Document.Text, "A replacement while the host runs replaces nothing.");

			pending.SetResult(true);

			Assert.IsTrue(await running);
			Assert.IsTrue(await bar.FindNextAsync(), "The bar calls the host again once its call ended.");
			Assert.HasCount(2, host.Steps);
		}
	}

	[TestMethod]
	public async Task ClosingTheBar_DuringACallOfTheHost_CancelsTheTokenOfTheHostAndEndsTheStepWithoutReopeningTheBar()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { WaitsForCancellation = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.Select(Sections.LastIndexOf("foo", StringComparison.Ordinal), 3);

			Task<bool> running = bar.FindNextAsync();

			Assert.IsFalse(running.IsCompleted);
			Assert.IsFalse(host.Tokens.Single().IsCancellationRequested);

			bar.Close();

			Assert.IsTrue(host.Tokens.Single().IsCancellationRequested, "Closing the bar cancels the call of the host.");
			Assert.IsFalse(await running, "The bar ended the call itself, so the step ends without a match and without an exception.");
			Assert.IsFalse(bar.IsOpen, "The step that the canceled call ended must not reopen the bar.");
		}
	}

	[TestMethod]
	public async Task ReplacingTheHost_DuringACallOfTheHost_CancelsTheTokenOfTheOldHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { WaitsForCancellation = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.Select(Sections.LastIndexOf("foo", StringComparison.Ordinal), 3);

			Task<bool> running = bar.FindNextAsync();

			bar.Host = new FakeHost(FindScopeKind.OpenDocuments);

			Assert.IsTrue(host.Tokens.Single().IsCancellationRequested);
			Assert.IsFalse(await running);
		}
	}

	[TestMethod]
	public async Task ASwapOfTheDocument_DuringACallOfTheHost_CancelsTheTokenOfTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { WaitsForCancellation = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.Select(Sections.LastIndexOf("foo", StringComparison.Ordinal), 3);

			Task<bool> running = bar.FindNextAsync();

			editor.Document = new TextDocument(Sections);

			Assert.IsTrue(host.Tokens.Single().IsCancellationRequested);
			Assert.IsFalse(await running);
		}
	}

	[TestMethod]
	public async Task ATokenTheCallerCancels_ReachesTheHostAndPropagatesAsAnOperationCanceledException()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { WaitsForCancellation = true };
		var bar = new FindBar(editor) { Host = host };
		using var source = new CancellationTokenSource();

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.Select(Sections.LastIndexOf("foo", StringComparison.Ordinal), 3);

			Task<bool> running = bar.FindNextAsync(source.Token);

			source.Cancel();

			await Assert.ThrowsAsync<OperationCanceledException>(async () => await running);

			Assert.IsTrue(host.Tokens.Single().IsCancellationRequested);
			Assert.IsTrue(bar.IsOpen, "A cancellation by the caller leaves the bar as it was.");

			host.WaitsForCancellation = false;

			Assert.IsTrue(await bar.FindNextAsync(), "The bar calls the host again once the canceled call ended, and wraps in the document when the host has no other.");
			Assert.HasCount(2, host.Tokens);
		}
	}

	[TestMethod]
	public async Task ATokenCanceledBeforeTheCall_ThrowsWithoutAskingTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments);
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.Select(Sections.LastIndexOf("foo", StringComparison.Ordinal), 3);

			await Assert.ThrowsAsync<OperationCanceledException>(async () => await bar.ReplaceAllAsync(new CancellationToken(canceled: true)));
			await Assert.ThrowsAsync<OperationCanceledException>(async () => await bar.FindAllAsync(new CancellationToken(canceled: true)));

			Assert.IsEmpty(host.ReplaceAlls);
			Assert.IsEmpty(host.FindAlls);
		}
	}

	[TestMethod]
	public async Task FindPreviousAsync_BeforeTheFirstMatchOfTheDocument_LeavesForThePreviousDocumentOfTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.Project) { StepResult = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.Project;

			editor.Select(Sections.IndexOf("foo", StringComparison.Ordinal), 3);

			Assert.IsTrue(await bar.FindPreviousAsync());

			(FindScopeKind kind, _, bool forward) = host.Steps.Single();

			Assert.AreEqual(FindScopeKind.Project, kind);
			Assert.IsFalse(forward);
		}
	}

	[TestMethod]
	public async Task FindNextAsync_WhenNoOtherDocumentHasAMatch_WrapsInTheDocument()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { StepResult = false };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.OpenDocuments;

			editor.Select(Sections.LastIndexOf("foo", StringComparison.Ordinal), 3);

			Assert.IsTrue(await bar.FindNextAsync());
			Assert.HasCount(1, host.Steps);
			Assert.AreEqual(Sections.IndexOf("foo", StringComparison.Ordinal), editor.SelectionStart);
		}
	}

	[TestMethod]
	public async Task FindNextAsync_InADocument_WithoutAMatch_AsksTheHostForTheNextDocument()
	{
		TextEditor editor = TestHost.CreateEditor("nothing here");
		var host = new FakeHost(FindScopeKind.Project) { StepResult = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Scope = FindScopeKind.Project;

			Assert.IsTrue(await bar.FindNextAsync());
			Assert.HasCount(1, host.Steps);
		}
	}

	[TestMethod]
	public async Task FindNextAsync_InAScopeInsideTheDocument_NeverAsksTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments);
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");

			editor.Select(Sections.LastIndexOf("foo", StringComparison.Ordinal), 3);

			Assert.IsTrue(await bar.FindNextAsync());
			Assert.IsEmpty(host.Steps);
		}
	}

	[TestMethod]
	public async Task FindAllAsync_SendsTheScopeAndTheStateToTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.Project) { Block = Level(Sections) };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			editor.CaretOffset = 3;

			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo", MatchCase: true);
			bar.ReplaceText = "baz";

			await bar.FindAllAsync();

			(FindScopeKind kind, FindBarState state, TextRange? range) = host.FindAlls.Last();

			Assert.AreEqual(FindScopeKind.CurrentDocument, kind);
			Assert.IsNull(range);
			Assert.AreEqual(new FindQuery("foo", MatchCase: true), state.Query);
			Assert.AreEqual("baz", state.ReplaceText);
			Assert.IsTrue(state.ShowReplace);

			bar.Scope = FindScopeKind.CurrentBlock;

			await bar.FindAllAsync();

			(kind, _, range) = host.FindAlls.Last();

			Assert.AreEqual(FindScopeKind.CurrentBlock, kind);
			Assert.AreEqual(Level(Sections).Range, range);

			bar.Scope = FindScopeKind.Project;

			await bar.FindAllAsync();

			Assert.AreEqual(FindScopeKind.Project, host.FindAlls.Last().Kind);
			Assert.IsNull(host.FindAlls.Last().Range);
			Assert.HasCount(3, host.FindAlls);
		}
	}

	[TestMethod]
	public async Task FindAllAsync_WithoutAHostOrAQuery_ListsNothing()
	{
		var host = new FakeHost();
		var withHost = new FindBar(TestHost.CreateEditor(Sections)) { Host = host };
		var withoutHost = new FindBar(TestHost.CreateEditor(Sections));

		using (TestHost.Realize(withHost))
		using (TestHost.Realize(withoutHost))
		{
			withHost.Open(showReplace: false);
			withoutHost.Open(showReplace: false);
			withoutHost.Query = new FindQuery("foo");

			await withHost.FindAllAsync();
			await withoutHost.FindAllAsync();

			Assert.IsEmpty(host.FindAlls, "An empty query lists nothing.");
		}
	}

	[TestMethod]
	public async Task ReplaceAllAsync_InAScopePastTheDocument_IsTheWorkOfTheHost()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments) { ReplaceResult = 12 };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "baz";
			bar.PreserveCase = true;
			bar.Scope = FindScopeKind.OpenDocuments;

			Assert.AreEqual(12, await bar.ReplaceAllAsync());

			(FindScopeKind kind, FindBarState state) = host.ReplaceAlls.Single();

			Assert.AreEqual(FindScopeKind.OpenDocuments, kind);
			Assert.AreEqual("baz", state.ReplaceText);
			Assert.IsTrue(state.PreserveCase);
			Assert.AreEqual(Sections, editor.Document.Text, "The host decides what changes, and asks first.");
		}
	}

	[TestMethod]
	public async Task ReplaceAllAsync_InTheDocument_ReplacesThereAsOneUndoStepAndLeavesTheHostOut()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments);
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "baz";

			Assert.AreEqual(3, await bar.ReplaceAllAsync());
			Assert.IsEmpty(host.ReplaceAlls);
			Assert.AreEqual(Sections.Replace("foo", "baz", StringComparison.Ordinal), editor.Document.Text);

			editor.Undo();

			Assert.AreEqual(Sections, editor.Document.Text, "Replace All is one step of the undo stack.");
		}
	}

	[TestMethod]
	public async Task ReplaceCurrentAsync_InAScopePastTheDocument_ReplacesAndThenLeavesTheDocumentWhenNoMatchFollows()
	{
		const string text = "foo bar";

		TextEditor editor = TestHost.CreateEditor(text);
		var host = new FakeHost(FindScopeKind.Project) { StepResult = true };
		var bar = new FindBar(editor) { Host = host };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "baz";
			bar.Scope = FindScopeKind.Project;

			editor.Select(0, 3);

			Assert.IsTrue(await bar.ReplaceCurrentAsync());
			Assert.AreEqual("baz bar", editor.Document.Text);
			Assert.HasCount(1, host.Steps);
			Assert.IsTrue(host.Steps[0].Forward);
		}
	}

	[TestMethod]
	public void History_RecordsTheQueryOfAStepAndTheTextOfAReplacementNewestFirst()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);

			bar.Query = new FindQuery("foo");
			bar.FindNext();

			bar.Query = new FindQuery("bar");
			bar.FindNext();

			bar.ReplaceText = "x";
			bar.ReplaceCurrent();

			bar.ReplaceText = "y";
			bar.ReplaceAll();

			Assert.AreSequenceEqual(["bar", "foo"], bar.FindHistory.Items);
			Assert.AreSequenceEqual(["y", "x"], bar.ReplaceHistory.Items);
		}
	}

	[TestMethod]
	public void History_IsSharedByBarsThatShareIt_AndHoldsTwentyTexts()
	{
		var search = new FindHistory();
		var replace = new FindHistory();
		var first = new FindBar(TestHost.CreateEditor(Sections)) { FindHistory = search, ReplaceHistory = replace };
		var second = new FindBar(TestHost.CreateEditor(Sections)) { FindHistory = search, ReplaceHistory = replace };

		using (TestHost.Realize(first))
		using (TestHost.Realize(second))
		{
			first.Open(showReplace: false);
			second.Open(showReplace: false);

			for (int i = 0; i < 25; i++)
			{
				(i % 2 == 0 ? first : second).Query = new FindQuery("foo" + i);
				(i % 2 == 0 ? first : second).FindNext();
			}

			Assert.HasCount(20, search.Items);
			Assert.AreEqual("foo24", search.Items[0]);
			Assert.AreSequenceEqual(search.Items, first.FindHistory.Items);
			Assert.IsEmpty(replace.Items);
		}
	}

	[TestMethod]
	public void History_SharedWithTheBarOfAClosedEditor_LetsTheBarGo()
	{
		var search = new FindHistory();
		var replace = new FindHistory();

		WeakReference bar = CreateBarThatShares(search, replace);

		CollectGarbage();

		// The host keeps its histories for as long as it runs, so a listener that held its bar would keep every closed editor alive.
		Assert.IsFalse(bar.IsAlive);

		Assert.IsTrue(search.Add("foo"), "A change after the bar is gone leaves the listener of the bar without a fault.");
		Assert.IsTrue(replace.Add("bar"));
	}

	[TestMethod]
	public void History_AssignedNull_IsRejected()
	{
		var bar = new FindBar(TestHost.CreateEditor(Sections));

		Assert.ThrowsExactly<ArgumentNullException>(() => bar.FindHistory = null!);
		Assert.ThrowsExactly<ArgumentNullException>(() => bar.ReplaceHistory = null!);
	}

	[TestMethod]
	public void Open_TakesTheStateOfAnotherBar_AndSelectsTheFirstMatchOrTheLastOne()
	{
		TextEditor editor = TestHost.CreateEditor(Sections);
		var host = new FakeHost(FindScopeKind.OpenDocuments);
		var bar = new FindBar(editor) { Host = host };
		var state = new FindBarState(new FindQuery("FOO", MatchCase: false), "baz", PreserveCase: true, FindScopeKind.OpenDocuments, ShowReplace: true);

		using (TestHost.Realize(bar))
		{
			bar.Open(state, fromEnd: false, focusQueryBox: false);

			Assert.IsTrue(bar.IsOpen);
			Assert.AreEqual(state, bar.State);
			Assert.IsTrue(bar.IsReplaceVisible);
			Assert.AreEqual(Sections.IndexOf("foo", StringComparison.Ordinal), editor.SelectionStart);

			bar.Open(state, fromEnd: true, focusQueryBox: false);

			Assert.AreEqual(Sections.LastIndexOf("foo", StringComparison.Ordinal), editor.SelectionStart);
			Assert.AreEqual(3, editor.SelectionLength);
		}
	}

	[TestMethod]
	public void Open_AScopePastTheDocumentThatTheHostDoesNotOffer_StartsOnTheDocument()
	{
		var bar = new FindBar(TestHost.CreateEditor(Sections));

		using (TestHost.Realize(bar))
		{
			bar.Open(new FindBarState(new FindQuery("foo"), string.Empty, PreserveCase: false, FindScopeKind.Project), fromEnd: false, focusQueryBox: false);

			Assert.AreEqual(FindScopeKind.CurrentDocument, bar.Scope);
		}
	}

	[TestMethod]
	public void Host_WithdrawnWhileItsScopeIsChosen_FallsBackToTheDocument()
	{
		var bar = new FindBar(TestHost.CreateEditor(Sections)) { Host = new FakeHost(FindScopeKind.Project) };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			bar.Scope = FindScopeKind.Project;
			Assert.AreEqual(FindScopeKind.Project, bar.Scope);

			bar.Host = null;

			Assert.AreEqual(FindScopeKind.CurrentDocument, bar.Scope);
			Assert.AreSequenceEqual([FindScopeKind.CurrentDocument], bar.ScopeItems.Select(static option => option.Kind));
		}
	}

	// The bar and its editor are created in a frame of their own, so no local of the calling test keeps the bar reachable.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference CreateBarThatShares(FindHistory search, FindHistory replace)
	{
		var bar = new FindBar(TestHost.CreateEditor(Sections)) { FindHistory = search, ReplaceHistory = replace };

		return new WeakReference(bar);
	}

	private static void CollectGarbage()
	{
		// The dispatcher holds the work that a new editor queued until it runs.
		for (int round = 0; round < 6; round++)
		{
#if AVALONIA
			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
			TestHost.PumpDispatcher(Dispatcher.CurrentDispatcher, DispatcherPriority.Background);
#endif
		}

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}
}

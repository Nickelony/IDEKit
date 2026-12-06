using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Covers what the editor context exposes of the open documents: the active document, the list of open
/// documents with their diagnostics, the bounds and exclusions the options set, and the change notice that fires
/// once after a burst of changes.
/// </summary>
[TestClass]
public sealed class EditorContextServiceTests
{
	private static readonly DocumentUri s_first = TestDocumentUris.Of("first.lua");
	private static readonly DocumentUri s_second = TestDocumentUris.Of("second.lua");

	[TestMethod]
	public void Constructor_NullDispatcher_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new EditorContextService(null!));

	[TestMethod]
	public void SetDocuments_NullList_Throws()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());
		Assert.ThrowsExactly<ArgumentNullException>(() => service.SetDocuments(null!));
	}

	[TestMethod]
	public void Capture_WithNoDocuments_HasNoActiveDocumentAndNoOpenDocuments()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());

		EditorContextSnapshot snapshot = service.Capture();

		Assert.IsNull(snapshot.Active);
		Assert.IsEmpty(snapshot.OpenDocuments);
	}

	[TestMethod]
	public void Capture_ASelectionAcrossLines_ReportsItsOffsetsPositionsAndText()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());

		var document = new FakeContextDocument(s_first, "alpha\r\nbeta\r\ngamma")
		{
			IsActive = true,
			LanguageId = "lua",
			CaretOffset = 13,
			Selection = new TextRange(3, 10),
			FirstVisibleLineIndex = 0,
			LastVisibleLineIndex = 1,
		};

		service.SetDocuments([document]);

		ActiveEditorContext active = service.Capture().Active!;

		Assert.AreSame(s_first, active.DocumentUri);
		Assert.AreEqual("lua", active.LanguageId);
		Assert.AreEqual(3, active.LineCount);
		Assert.AreEqual(13, active.CaretOffset);
		Assert.AreEqual(new TextPosition(2, 0), active.Caret);
		Assert.AreEqual(new TextRange(3, 10), active.Selection);
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 3), new TextPosition(2, 0)), active.SelectionPositionRange);
		Assert.AreEqual("ha\r\nbeta\r\n", active.SelectedText);
		Assert.IsFalse(active.SelectedTextTruncated);
		Assert.AreEqual(0, active.FirstVisibleLineIndex);
		Assert.AreEqual(1, active.LastVisibleLineIndex);
	}

	[TestMethod]
	public void Capture_AnEmptySelection_IsTheCaretWithNoText()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());

		service.SetDocuments([
			new FakeContextDocument(s_first, "one two")
			{
				IsActive = true,
				CaretOffset = 4,
				Selection = new TextRange(4, 0),
			},
		]);

		ActiveEditorContext active = service.Capture().Active!;

		Assert.AreEqual(string.Empty, active.SelectedText);
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 4), new TextPosition(0, 4)), active.SelectionPositionRange);
		Assert.IsNull(active.FirstVisibleLineIndex);
		Assert.IsNull(active.LastVisibleLineIndex);
	}

	[TestMethod]
	public void Capture_TwoOpenDocumentsWithOneUnsaved_ListsBothAndMarksTheActiveOne()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());

		service.SetDocuments([
			new FakeContextDocument(s_first, "one") { IsActive = true },
			new FakeContextDocument(s_second, "two") { IsDirty = true, LanguageId = "json" },
		]);

		EditorContextSnapshot snapshot = service.Capture();

		Assert.HasCount(2, snapshot.OpenDocuments);
		Assert.AreSame(s_first, snapshot.OpenDocuments[0].DocumentUri);
		Assert.IsTrue(snapshot.OpenDocuments[0].IsActive);
		Assert.IsFalse(snapshot.OpenDocuments[0].IsDirty);
		Assert.AreSame(s_second, snapshot.OpenDocuments[1].DocumentUri);
		Assert.IsFalse(snapshot.OpenDocuments[1].IsActive);
		Assert.IsTrue(snapshot.OpenDocuments[1].IsDirty);
		Assert.AreEqual("json", snapshot.OpenDocuments[1].LanguageId);
		Assert.AreSame(s_first, snapshot.Active!.DocumentUri);
	}

	[TestMethod]
	public void Capture_TwoDocumentsThatReportThemselvesActive_TakesTheFirstAsTheActiveOne()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());

		service.SetDocuments([
			new FakeContextDocument(s_first, "one") { IsActive = true },
			new FakeContextDocument(s_second, "two") { IsActive = true },
		]);

		EditorContextSnapshot snapshot = service.Capture();

		Assert.AreSame(s_first, snapshot.Active!.DocumentUri);
		Assert.IsTrue(snapshot.OpenDocuments[0].IsActive);
		Assert.IsFalse(snapshot.OpenDocuments[1].IsActive);
	}

	[TestMethod]
	public void Capture_DiagnosticsOfEveryOpenDocument_ComeFromTheSourceInTheTextTheEditorShows()
	{
		var diagnostics = new FakeContextDiagnostics();
		using var service = new EditorContextService(new FakeUiDispatcher(), diagnostics);

		diagnostics.Set(s_second, new TextRange(5, 3));
		service.SetDocuments([new FakeContextDocument(s_first, "one") { IsActive = true }, new FakeContextDocument(s_second, "one\r\ntwo")]);

		EditorContextSnapshot snapshot = service.Capture();

		Assert.AreEqual(0, snapshot.OpenDocuments[0].DiagnosticCount);
		Assert.IsEmpty(snapshot.OpenDocuments[0].Diagnostics);
		Assert.AreEqual(1, snapshot.OpenDocuments[1].DiagnosticCount);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 3)), snapshot.OpenDocuments[1].Diagnostics[0].Range);
		Assert.AreEqual(DiagnosticSeverity.Warning, snapshot.OpenDocuments[1].Diagnostics[0].Severity);
	}

	[TestMethod]
	public void Capture_MoreDiagnosticsThanTheBound_KeepsTheBoundAndTheFullCount()
	{
		var diagnostics = new FakeContextDiagnostics();
		var options = new EditorContextOptions { MaxDiagnosticsPerDocument = 2 };

		using var service = new EditorContextService(new FakeUiDispatcher(), diagnostics, options);

		diagnostics.Set(s_first, new TextRange(0, 1), new TextRange(1, 1), new TextRange(2, 1), new TextRange(3, 1));
		service.SetDocuments([new FakeContextDocument(s_first, "abcdef") { IsActive = true }]);

		OpenDocumentContext open = service.Capture().OpenDocuments[0];

		Assert.AreEqual(4, open.DiagnosticCount);
		Assert.HasCount(2, open.Diagnostics);
	}

	[TestMethod]
	public void Capture_ADocumentTheHostHides_AppearsNowhereAndIsNeverActive()
	{
		var options = new EditorContextOptions { IsDocumentExposed = uri => !ReferenceEquals(uri, s_first) };
		using var service = new EditorContextService(new FakeUiDispatcher(), diagnostics: null, options);

		service.SetDocuments([new FakeContextDocument(s_first, "private") { IsActive = true }, new FakeContextDocument(s_second, "shown")]);

		EditorContextSnapshot snapshot = service.Capture();

		Assert.IsNull(snapshot.Active);
		Assert.HasCount(1, snapshot.OpenDocuments);
		Assert.AreSame(s_second, snapshot.OpenDocuments[0].DocumentUri);
	}

	[TestMethod]
	public void Capture_OptionsThatExposeLess_DropTheSelectedTextTheOpenDocumentsAndTheDiagnostics()
	{
		var diagnostics = new FakeContextDiagnostics();
		diagnostics.Set(s_first, new TextRange(0, 1));

		var options = new EditorContextOptions { IncludeSelectedText = false, IncludeOpenDocuments = false };
		using var service = new EditorContextService(new FakeUiDispatcher(), diagnostics, options);

		service.SetDocuments([new FakeContextDocument(s_first, "abc") { IsActive = true, Selection = new TextRange(0, 2) }]);

		EditorContextSnapshot snapshot = service.Capture();

		Assert.AreEqual(string.Empty, snapshot.Active!.SelectedText);
		Assert.AreEqual(new TextRange(0, 2), snapshot.Active.Selection);
		Assert.IsEmpty(snapshot.OpenDocuments);
		Assert.AreEqual(0, diagnostics.ReadCount);
	}

	[TestMethod]
	public void Capture_OptionsWithoutDiagnostics_NeverAskTheSource()
	{
		var diagnostics = new FakeContextDiagnostics();
		var options = new EditorContextOptions { IncludeDiagnostics = false };

		using var service = new EditorContextService(new FakeUiDispatcher(), diagnostics, options);

		diagnostics.Set(s_first, new TextRange(0, 1));
		service.SetDocuments([new FakeContextDocument(s_first, "abc") { IsActive = true }]);

		Assert.IsNull(service.Capture().OpenDocuments[0].DiagnosticCount);
		Assert.AreEqual(0, diagnostics.ReadCount);
	}

	[TestMethod]
	public void Capture_WithoutADiagnosticsSource_ReportsNoCountAndACollectedCleanDocumentReportsZero()
	{
		using var withoutSource = new EditorContextService(new FakeUiDispatcher());

		withoutSource.SetDocuments([new FakeContextDocument(s_first, "abc") { IsActive = true }]);

		OpenDocumentContext uncollected = withoutSource.Capture().OpenDocuments[0];

		Assert.IsNull(uncollected.DiagnosticCount);
		Assert.IsEmpty(uncollected.Diagnostics);

		using var withSource = new EditorContextService(new FakeUiDispatcher(), new FakeContextDiagnostics());

		withSource.SetDocuments([new FakeContextDocument(s_first, "abc") { IsActive = true }]);

		Assert.AreEqual(0, withSource.Capture().OpenDocuments[0].DiagnosticCount);
	}

	[TestMethod]
	public void Capture_ASelectionLongerThanTheBound_IsCutWithoutSplittingASurrogatePair()
	{
		var options = new EditorContextOptions { MaxSelectedTextCharacters = 3 };
		using var service = new EditorContextService(new FakeUiDispatcher(), diagnostics: null, options);

		// The code units are a, b, the high surrogate of U+1F600, its low surrogate, c.
		const string text = "ab\U0001F600c";

		service.SetDocuments([new FakeContextDocument(s_first, text) { IsActive = true, Selection = new TextRange(0, text.Length) }]);

		ActiveEditorContext active = service.Capture().Active!;

		Assert.AreEqual("ab", active.SelectedText);
		Assert.IsTrue(active.SelectedTextTruncated);
	}

	[TestMethod]
	public void Capture_AnEditorThatReportsOffsetsOutsideTheText_ClampsThem()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());

		service.SetDocuments([
			new FakeContextDocument(s_first, "abc")
			{
				IsActive = true,
				CaretOffset = 99,
				Selection = new TextRange(2, 50),
			},
		]);

		ActiveEditorContext active = service.Capture().Active!;

		Assert.AreEqual(3, active.CaretOffset);
		Assert.AreEqual(new TextRange(0, 3), active.Selection);
	}

	[TestMethod]
	public void Changed_ABurstOfChanges_FiresOnceAfterTheyStop()
	{
		var dispatcher = new FakeUiDispatcher();

		using var service = new EditorContextService(
			dispatcher,
			diagnostics: null,
			new EditorContextOptions { DebounceDelay = TimeSpan.FromMilliseconds(120) }
		);

		var document = new FakeContextDocument(s_first, "abc") { IsActive = true };

		int raised = 0;

		service.Changed += (_, _) => raised++;
		service.SetDocuments([document]);
		dispatcher.RunPending();
		raised = 0;

		document.Raise();
		document.Raise();
		document.Raise();

		Assert.AreEqual(0, raised);
		Assert.AreEqual(1, dispatcher.PendingCount);
		Assert.AreEqual(TimeSpan.FromMilliseconds(120), dispatcher.RequestedDelays[^1]);

		dispatcher.RunPending();

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Changed_SetDocuments_AnnouncesTheNewSetOnce()
	{
		var dispatcher = new FakeUiDispatcher();
		using var service = new EditorContextService(dispatcher);

		int raised = 0;

		service.Changed += (_, _) => raised++;

		service.SetDocuments([new FakeContextDocument(s_first, "abc")]);
		service.SetDocuments([new FakeContextDocument(s_first, "abc"), new FakeContextDocument(s_second, "def")]);

		dispatcher.RunPending();

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Changed_ADocumentTheSetReplaced_NoLongerNotifies()
	{
		var dispatcher = new FakeUiDispatcher();
		using var service = new EditorContextService(dispatcher);
		var replaced = new FakeContextDocument(s_first, "abc");

		service.SetDocuments([replaced]);
		service.SetDocuments([]);

		dispatcher.RunPending();

		int raised = 0;

		service.Changed += (_, _) => raised++;
		replaced.Raise();
		dispatcher.RunPending();

		Assert.AreEqual(0, raised);
		Assert.AreEqual(0, replaced.SubscriberCount);
	}

	[TestMethod]
	public void Changed_ADiagnosticsChangeOnAnotherThread_IsAnnouncedOnTheDispatcher()
	{
		var dispatcher = new OffThreadDispatcher();
		var diagnostics = new FakeContextDiagnostics();

		using var service = new EditorContextService(dispatcher, diagnostics);
		int raised = 0;

		service.Changed += (_, _) => raised++;
		diagnostics.Raise();

		Assert.AreEqual(1, dispatcher.PostedCount);
		dispatcher.RunPosted();
		dispatcher.RunScheduled();

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void RaiseChanged_AfterDispose_AnnouncesNothing()
	{
		var dispatcher = new FakeUiDispatcher();
		var service = new EditorContextService(dispatcher);

		int raised = 0;

		service.Changed += (_, _) => raised++;
		service.Dispose();
		service.RaiseChanged();
		dispatcher.RunPending();

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void SetDocumentsAndCapture_AfterDispose_DoNothingAndReturnAnEmptySnapshot()
	{
		var dispatcher = new FakeUiDispatcher();
		var kept = new FakeContextDocument(s_first, "abc") { IsActive = true };
		var late = new FakeContextDocument(s_second, "def") { IsActive = true };
		var service = new EditorContextService(dispatcher);

		service.SetDocuments([kept]);
		service.Dispose();

		int raised = 0;

		service.Changed += (_, _) => raised++;
		service.SetDocuments([late]);
		dispatcher.RunPending();

		EditorContextSnapshot snapshot = service.Capture();

		Assert.AreEqual(0, raised);
		Assert.AreEqual(0, late.SubscriberCount);
		Assert.IsNull(snapshot.Active);
		Assert.IsEmpty(snapshot.OpenDocuments);
	}

	[TestMethod]
	public void Dispose_StopsWatchingTheDocumentsAndTheDiagnostics()
	{
		var diagnostics = new FakeContextDiagnostics();
		var document = new FakeContextDocument(s_first, "abc");
		var service = new EditorContextService(new FakeUiDispatcher(), diagnostics);

		service.SetDocuments([document]);

		service.Dispose();
		service.Dispose();

		Assert.AreEqual(0, document.SubscriberCount);
		Assert.AreEqual(0, diagnostics.SubscriberCount);
	}

	[TestMethod]
	public void Options_InvalidBounds_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EditorContextOptions { MaxSelectedTextCharacters = -1 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EditorContextOptions { MaxDiagnosticsPerDocument = -1 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EditorContextOptions { DebounceDelay = TimeSpan.FromSeconds(-1) });
	}

	// A dispatcher the test thread does not own, so a call from the test thread must post.
	private sealed class OffThreadDispatcher : IUiDispatcher
	{
		private readonly List<Action> _posted = [];
		private readonly List<Action> _scheduled = [];

		public int PostedCount => _posted.Count;

		public bool CheckAccess() => false;

		public void VerifyAccess() { }

		public void Invoke(Action callback) => callback();

		public TResult Invoke<TResult>(Func<TResult> callback) => callback();

		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
		{
			if (cancellationToken.IsCancellationRequested)
				return Task.FromCanceled(cancellationToken);

			callback();
			return Task.CompletedTask;
		}

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _posted.Add(callback);

		public IDisposable Schedule(TimeSpan delay, Action callback)
		{
			_scheduled.Add(callback);
			return new NoopSubscription();
		}

		public void RunPosted()
		{
			foreach (Action callback in _posted.ToArray())
				callback();
		}

		public void RunScheduled()
		{
			foreach (Action callback in _scheduled.ToArray())
				callback();
		}

		private sealed class NoopSubscription : IDisposable
		{
			public void Dispose() { }
		}
	}

	private sealed class FakeContextDocument(DocumentUri documentUri, string text) : IEditorContextDocument
	{
		private EventHandler? _changed;

		public DocumentUri DocumentUri { get; } = documentUri;

		public string? LanguageId { get; init; }

		public bool IsActive { get; init; }

		public bool IsDirty { get; init; }

		public int CaretOffset { get; init; }

		public TextRange Selection { get; init; }

		public int? FirstVisibleLineIndex { get; init; }

		public int? LastVisibleLineIndex { get; init; }

		public int SubscriberCount => _changed?.GetInvocationList().Length ?? 0;

		public event EventHandler? Changed
		{
			add => _changed += value;
			remove => _changed -= value;
		}

		public EditorViewSnapshot CaptureView() => new(text, CaretOffset, Selection, FirstVisibleLineIndex, LastVisibleLineIndex);

		public void Raise() => _changed?.Invoke(this, EventArgs.Empty);
	}

	private sealed class FakeContextDiagnostics : IContextDiagnosticsSource
	{
		private readonly Dictionary<DocumentUri, TextRange[]> _ranges = [];

		private EventHandler? _changed;

		public int ReadCount { get; private set; }

		public int SubscriberCount => _changed?.GetInvocationList().Length ?? 0;

		public event EventHandler? Changed
		{
			add => _changed += value;
			remove => _changed -= value;
		}

		public void Set(DocumentUri documentUri, params TextRange[] ranges) => _ranges[documentUri] = ranges;

		public void Raise() => _changed?.Invoke(this, EventArgs.Empty);

		public IReadOnlyList<ContextDiagnostic> GetDiagnostics(DocumentUri documentUri, TextLineMap lines)
		{
			ReadCount++;

			return _ranges.TryGetValue(documentUri, out TextRange[]? ranges)
				?
				[
					.. ranges.Select(range => new ContextDiagnostic(
						Severity: DiagnosticSeverity.Warning,
						Message: "problem",
						Code: null,
						Source: null,
						Range: lines.GetPositionRange(range)
					)),
				]
				: [];
		}
	}
}

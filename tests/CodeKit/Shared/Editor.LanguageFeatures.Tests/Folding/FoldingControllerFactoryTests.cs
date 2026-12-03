using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Folding;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Folding;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the factory wires a folding controller to a real text area: the folding manager
/// and its margin, the edit notifications, and the state of the folds across answers. The request ordering is covered
/// by the controller tests, which run without an editor.
/// </summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class FoldingControllerFactoryTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("folding-factory.lua");

	// Lines 0 to 2 and 4 to 6 hold a function each; the folds start at offsets 12 and 48 and end at offsets 23 and 59.
	private const string Text = "function f()\n  body\nend\nlocal x = 1\nfunction g()\n  body\nend\n";

	private static readonly FoldingControllerOptions s_fastOptions = FoldingControllerOptions.Default with
	{
		DebounceDelay = TimeSpan.FromMilliseconds(1.0),
	};

	private static FoldingManager? ManagerOf(TextEditor editor) => editor.TextArea.GetService(typeof(FoldingManager)) as FoldingManager;

	private static FoldingSection[] SectionsOf(TextEditor editor) => [.. ManagerOf(editor)?.AllFoldings ?? []];

	private static FoldingController Create(TextEditor editor, FunctionBlockProvider provider, Action<FoldingChevronMargin>? configureMargin = null)
	{
		return FoldingControllerFactory.Create(textArea: editor.TextArea, DocumentUri, provider, configureMargin, options: s_fastOptions);
	}

	[TestMethod]
	public void Create_InstallsAChevronMarginConfiguredByTheHost_AndDisposeRemovesTheManagerAndTheMargin()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		FoldingChevronMargin? configured = null;

		FoldingController controller = Create(editor, new FunctionBlockProvider(), margin => configured = margin);

		Assert.IsNotNull(ManagerOf(editor));
		Assert.AreSame(Assert.ContainsSingle(editor.TextArea.LeftMargins.OfType<FoldingChevronMargin>()), configured);

		// The editor's own margin is replaced, so the gutter holds one folding margin.
		Assert.IsEmpty(editor.TextArea.LeftMargins.OfType<FoldingMargin>());

		controller.Dispose();

		Assert.IsNull(ManagerOf(editor));
		Assert.IsEmpty(editor.TextArea.LeftMargins.OfType<FoldingChevronMargin>());
	}

	[TestMethod]
	public void Pull_FoldsTheLinesBelowTheFirstLineOfEachRange()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider();

		using FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => SectionsOf(editor).Length == 2);

		FoldingSection[] sections = SectionsOf(editor);

		Assert.AreEqual(12, sections[0].StartOffset);
		Assert.AreEqual(23, sections[0].EndOffset);
		Assert.AreEqual(48, sections[1].StartOffset);
		Assert.AreEqual(59, sections[1].EndOffset);
		Assert.IsFalse(sections[0].IsFolded);
		Assert.AreEqual(Text, provider.Requests[0].DocumentText);
	}

	[TestMethod]
	public void TheCollapsedText_BecomesTheTitleOfTheFold()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider { CollapsedText = "f()...end" };

		using FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => SectionsOf(editor).Length == 2);

		Assert.AreEqual("f()...end", SectionsOf(editor)[0].Title);
	}

	[TestMethod]
	public void ACollapsedFold_StaysCollapsed_WhenTheNextAnswerHoldsTheSameFoldAfterAnEdit()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider();

		using FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => SectionsOf(editor).Length == 2);

		FoldingSection[] before = SectionsOf(editor);
		before[0].IsFolded = true;

		// The edit moves both sections with their text, and the next answer describes the same functions two lines lower.
		editor.Document.Insert(0, "-- header\n");

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 2 && SectionsOf(editor)[0].StartOffset == 22);

		FoldingSection[] after = SectionsOf(editor);

		Assert.AreEqual(2, after.Length);
		Assert.AreSame(before[0], after[0]);
		Assert.IsTrue(after[0].IsFolded);
		Assert.IsFalse(after[1].IsFolded);
	}

	[TestMethod]
	public void TheFolds_MoveWithAnEdit_BeforeTheNextAnswerArrives()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider();

		using FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => SectionsOf(editor).Length == 2);

		// The provider never answers the request that the edit schedules.
		provider.Hold = true;
		editor.Document.Insert(0, "xx");

		FoldingSection[] sections = SectionsOf(editor);

		Assert.AreEqual(14, sections[0].StartOffset);
		Assert.AreEqual(25, sections[0].EndOffset);
		Assert.AreEqual(50, sections[1].StartOffset);

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 2);

		Assert.AreEqual(14, SectionsOf(editor)[0].StartOffset);
	}

	[TestMethod]
	public void AFoldThatTheNextAnswerOmits_IsRemoved_AndAnEmptyAnswerRemovesEveryFold()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider();

		using FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => SectionsOf(editor).Length == 2);

		// Deleting the first function leaves one block for the next answer to describe.
		editor.Document.Remove(0, 24);

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 2 && SectionsOf(editor).Length == 1);

		Assert.AreEqual(24, SectionsOf(editor)[0].StartOffset);

		editor.Document.Text = "local x = 1";

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 3 && SectionsOf(editor).Length == 0);
	}

	[TestMethod]
	public void DocumentSwap_RemovesTheManagerAndTheMargin_AndAsksNothingMore()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider();

		using FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => SectionsOf(editor).Length == 2);

		TextDocument first = editor.Document;
		editor.Document = new TextDocument(Text);

		Assert.IsNull(ManagerOf(editor));
		Assert.IsEmpty(editor.TextArea.LeftMargins.OfType<FoldingChevronMargin>());

		// Neither document's edits ask, because a request would carry the new document's text under the old document's id.
		first.Insert(0, "ignored\n");
		editor.Document.Insert(0, "now\n");

		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(40.0));

		Assert.HasCount(1, provider.Requests);
	}

	[TestMethod]
	public void Dispose_StopsAskingOnEdits()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider();

		FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 1);

		controller.Dispose();

		editor.Document.Insert(0, "-- header\n");
		editor.Document = new TextDocument(Text);
		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(40.0));

		Assert.HasCount(1, provider.Requests);
	}

	[TestMethod]
	public void Dispose_LeavesTheControllerCollectable_WhileTheEditorStaysAlive()
	{
		TextEditor editor = TestHost.CreateEditor(Text);

		WeakReference controller = CreateAndDispose(editor);

		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(40.0));

		for (int attempt = 0; attempt < 5 && controller.IsAlive; attempt++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
		}

		Assert.IsFalse(controller.IsAlive, "The editor still holds the disposed controller.");
		Assert.IsNull(ManagerOf(editor));

		GC.KeepAlive(editor);
	}

	// The controller lives only in this frame, so after it returns the editor's references are the only ones that could keep it alive.
	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	private static WeakReference CreateAndDispose(TextEditor editor)
	{
		var provider = new FunctionBlockProvider();

		FoldingController controller = Create(editor, provider);

		DispatcherTestHelpers.PumpUntil(() => SectionsOf(editor).Length == 2);
		editor.Document.Insert(0, "x");

		controller.Dispose();

		return new WeakReference(controller);
	}

	[TestMethod]
	public void Create_WhenTheTextAreaHasAFoldingManager_ThrowsAndLeavesItInPlace()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var installed = FoldingManager.Install(editor.TextArea);

		Assert.ThrowsExactly<InvalidOperationException>(() => Create(editor, new FunctionBlockProvider()));

		Assert.AreSame(installed, ManagerOf(editor));
	}

	[TestMethod]
	public void Create_WhenTheHostCallbackThrows_LeavesNoManager()
	{
		TextEditor editor = TestHost.CreateEditor(Text);

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			Create(editor, new FunctionBlockProvider(), configureMargin: _ => throw new InvalidOperationException("The host failed."))
		);

		Assert.IsNull(ManagerOf(editor));
		Assert.IsEmpty(editor.TextArea.LeftMargins.OfType<FoldingChevronMargin>());
	}

	[TestMethod]
	public void Create_InvalidArguments_Throw()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var provider = new FunctionBlockProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() => FoldingControllerFactory.Create(textArea: null!, DocumentUri, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => FoldingControllerFactory.Create(editor.TextArea, DocumentUri, provider: null!));

		Assert.ThrowsExactly<ArgumentException>(() =>
			FoldingControllerFactory.Create(editor.TextArea, documentUri: TestDocumentUris.Of(" "), provider)
		);

		Assert.IsNull(ManagerOf(editor));
	}

	/// <summary>
	/// Folds each function of the text it is asked about, from its first line to its <c>end</c> line.
	/// </summary>
	private sealed class FunctionBlockProvider : IFoldingRangeProvider
	{
		internal List<FoldingRangeRequest> Requests { get; } = [];

		internal bool Hold { get; set; }

		internal string? CollapsedText { get; set; }

		public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);

			if (Hold)
				return new TaskCompletionSource<IReadOnlyList<FoldingRange>?>().Task;

			string[] lines = request.DocumentText.Split('\n');
			List<FoldingRange> ranges = [];

			for (int line = 0; line < lines.Length; line++)
			{
				if (!lines[line].StartsWith("function", StringComparison.Ordinal))
					continue;

				int end = Array.FindIndex(lines, line, candidate => candidate == "end");

				if (end > line)
					ranges.Add(new FoldingRange(line, end) { CollapsedText = CollapsedText });
			}

			return Task.FromResult<IReadOnlyList<FoldingRange>?>(ranges);
		}
	}
}

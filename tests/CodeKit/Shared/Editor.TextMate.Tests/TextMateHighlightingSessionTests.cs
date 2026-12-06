using TextMateSharp.Model;
using Nickelony.CodeKit.Editor.Overview;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using static Nickelony.CodeKit.TextMate.Avalonia.Tests.TextMateRunStyleTestHelpers;

namespace Nickelony.CodeKit.TextMate.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using static Nickelony.CodeKit.TextMate.Wpf.Tests.TextMateRunStyleTestHelpers;

namespace Nickelony.CodeKit.TextMate.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class TextMateHighlightingSessionTests
{
	[TestMethod]
	public void Start_CreatesResourcesAndStartsTokenization()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };
		var layered = new NoOpTransformer();

		editor.TextArea.TextView.LineTransformers.Add(layered);

		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		try
		{
			// The syntax colors are the bottom layer, so a transformer added earlier still paints over them.
			Assert.AreSame(session.Colorizer, editor.TextArea.TextView.LineTransformers[0]);
			Assert.IsGreaterThan(0, editor.TextArea.TextView.LineTransformers.IndexOf(layered));

			// Tokenization starts because the colorizer registers itself as a model listener.
			Assert.IsFalse(session.Model.IsStopped);
			WaitForTokenization(session.Model, lineIndex: 0);

			Assert.AreEqual(editor.Document.LineCount, session.LineList.GetNumberOfLines());
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void GetLineColors_OfATokenizedLine_ReturnsTheRunsOfTheThemeColors()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };

		var session = TextMateHighlightingSession.Start(
			editor.TextArea.TextView,
			CreateGrammar("lua"),
			CreateTheme(new TextMateTokenThemeRule { Scope = "keyword", Foreground = "#123456" })
		);

		try
		{
			WaitForTokenization(session.Model, lineIndex: 0);

			IReadOnlyList<LineColorRun>? runs = session.GetLineColors(0);

			Assert.IsNotNull(runs);
			Assert.AreEqual(new LineColorRun(new TextRange(0, 5), new ArgbColor(A: 255, R: 0x12, G: 0x34, B: 0x56)), runs[0], "The keyword local is the first run.");
			Assert.IsNull(session.GetLineColors(5), "A line past the end of the document has no colors.");
			Assert.IsNull(session.GetLineColors(-1));
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void LinesChanged_AfterATokenizerPass_NamesTheLinesItReached()
	{
		var editor = new TextEditor { Document = new TextDocument("local a = 1\nlocal b = 2\n") };
		var changed = new List<LineColorsChangedEventArgs>();
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		try
		{
			// The pass that Start begins ends before the test listens, so every event that arrives belongs to the insert.
			WaitForTokenization(session.Model, session.LineList);

			session.LineColorsChanged += (_, e) =>
			{
				lock (changed)
					changed.Add(e);
			};

			editor.Document.Insert(0, "-- note\n");

			// The model has tokens for a line before the session raises its event for them, so the test waits for the event.
			bool raised = SpinWait.SpinUntil(
				() =>
				{
					lock (changed)
						return changed.Count > 0;
				},

				TimeSpan.FromSeconds(30.0)
			);

			Assert.IsTrue(raised, "The session raised no change of line colors after the tokenizer pass.");

			WaitForTokenization(session.Model, session.LineList);

			LineColorsChangedEventArgs[] events;

			lock (changed)
				events = [.. changed];

			// The inserted line is the first one, and no range reaches past the last line of the document.
			Assert.IsTrue(events.Any(e => e.FirstLineIndex <= 0 && e.LastLineIndex >= 0), "No event covers the inserted line.");
			Assert.IsTrue(
				events.All(e => e.LastLineIndex < editor.Document.LineCount),
				"An event names a line past the end: " + string.Join(", ", events.Select(e => $"{e.FirstLineIndex}-{e.LastLineIndex}"))
			);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void LinesChanged_ANotificationWithoutRangesOrWithAZeroBasedOne_CoversTheWholeDocument()
	{
		var editor = new TextEditor { Document = new TextDocument("local a = 1\nlocal b = 2\n") };
		var changed = new List<LineColorsChangedEventArgs>();
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		try
		{
			WaitForTokenization(session.Model, session.LineList);

			session.LineColorsChanged += (_, e) => changed.Add(e);

			var listener = (IModelTokensChangedListener)session;

			listener.ModelTokensChanged(new ModelTokensChangedEvent([], session.Model));
			listener.ModelTokensChanged(new ModelTokensChangedEvent([new TextMateSharp.Model.Range(0, 1)], session.Model));
			listener.ModelTokensChanged(new ModelTokensChangedEvent([new TextMateSharp.Model.Range(2, 3)], session.Model));

			Assert.HasCount(3, changed);

			foreach (LineColorsChangedEventArgs whole in changed.Take(2))
			{
				Assert.AreEqual(0, whole.FirstLineIndex);
				Assert.AreEqual(int.MaxValue - 1, whole.LastLineIndex);
			}

			Assert.AreEqual(1, changed[2].FirstLineIndex, "A range that is one-based names its own lines.");
			Assert.AreEqual(2, changed[2].LastLineIndex);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void Start_ResolverUsesTheSuppliedThemeAndLogger()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };
		var logger = new RecordingLogger();

		var session = TextMateHighlightingSession.Start(
			textView: editor.TextArea.TextView,
			grammar: CreateGrammar("lua"),

			theme: CreateTheme(
				new TextMateTokenThemeRule { Scope = "keyword", Foreground = "#123456" },
				new TextMateTokenThemeRule { Scope = "string", Foreground = "not-a-color" }
			),

			logger
		);

		try
		{
			// The exposed resolver resolves against the supplied theme and reports malformed rules
			// through the supplied logger.
			Assert.AreEqual("#FF123456", GetForegroundColor(session.StyleResolver.Resolve(["source.lua", "keyword.control.lua"])));
			Assert.Contains(message => message.Contains("not-a-color", StringComparison.Ordinal), logger.Messages);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void Dispose_DetachesTransformerAndDisposesModel()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		session.Dispose();

		// Disposing the model also stops its tokenizer thread and disposes the line list.
		Assert.IsTrue(session.Model.IsStopped);
		Assert.DoesNotContain(session.Colorizer, editor.TextArea.TextView.LineTransformers);

		// The disposal is idempotent.
		session.Dispose();
	}

	[TestMethod]
	public void Theme_RecolorsWithoutTokenizingAgainOrMovingTheColorizer()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };

		var session = TextMateHighlightingSession.Start(
			editor.TextArea.TextView,
			CreateGrammar("lua"),
			CreateTheme(new TextMateTokenThemeRule { Scope = "keyword", Foreground = "#123456" })
		);

		try
		{
			editor.TextArea.TextView.LineTransformers.Add(new NoOpTransformer());
			TextMateTokenTheme dark = CreateTheme(new TextMateTokenThemeRule { Scope = "keyword", Foreground = "#654321" });

			session.Theme = dark;

			Assert.AreSame(dark, session.Theme);
			Assert.AreEqual("#FF654321", GetForegroundColor(session.StyleResolver.Resolve(["source.lua", "keyword.control.lua"])));
			Assert.AreSame(session.Colorizer, editor.TextArea.TextView.LineTransformers[0]);
			Assert.IsFalse(session.Model.IsStopped);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void Dispose_ThenDocumentEdits_LeaveTheSnapshotDetached()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		session.Dispose();

		// The line list detached from the document, so later edits do not reach it; its snapshot
		// stays at the last tracked state of the document.
		editor.Document.Insert(0, "-- comment\n");
		editor.Document.Text = "x";

		Assert.AreEqual(2, session.LineList.GetNumberOfLines());
		Assert.AreEqual("local value = 1\n", session.LineList.GetLineTextIncludingTerminators(0).ToString());
	}

	[TestMethod]
	public void DocumentSwap_DoesNotRebindTheSession()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		try
		{
			editor.Document = new TextDocument("local other = 2\n");
			editor.Document.Insert(0, "-- comment\n");

			// Following a document swap is host policy: the session keeps tracking the document it was
			// started with until the host disposes it and starts a new one.
			Assert.AreEqual(2, session.LineList.GetNumberOfLines());
			Assert.AreEqual("local value = 1\n", session.LineList.GetLineTextIncludingTerminators(0).ToString());
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void Start_WithoutDocument_Throws()
	{
		var editor = new TextEditor { Document = null };

		// The session tokenizes the document the view renders, so a view without a document cannot
		// start one; the misuse is rejected instead of producing a session that never colorizes.
		Assert.ThrowsExactly<InvalidOperationException>(() =>
			TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme())
		);
	}

	[TestMethod]
	public void Start_NullArgument_ThrowsArgumentNullException()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			TextMateHighlightingSession.Start(textView: null!, CreateGrammar("lua"), new TextMateTokenTheme())
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			TextMateHighlightingSession.Start(editor.TextArea.TextView, grammar: null!, new TextMateTokenTheme())
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), theme: null!)
		);
	}

	[TestMethod]
	public void Theme_SetToNull_ThrowsAndKeepsTheCurrentTheme()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };
		var theme = new TextMateTokenTheme();
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), theme);

		try
		{
			Assert.ThrowsExactly<ArgumentNullException>(() => session.Theme = null!);
			Assert.AreSame(theme, session.Theme);
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void Start_WhenSetupFailsAfterResourceAllocation_DisposesTheCreatedResources()
	{
		var editor = new TextEditor { Document = new TextDocument("local value = 1\n") };

		int editorTransformerCount = editor.TextArea.TextView.LineTransformers.Count;
		TextMateDocumentLineList? createdLineList = null;

		// The hook fails inside the window between resource creation and grammar application, which is the
		// window the rollback covers.
		Assert.ThrowsExactly<InvalidOperationException>(() =>
			TextMateHighlightingSession.Start(
				textView: editor.TextArea.TextView,
				grammar: CreateGrammar("lua"),
				theme: new TextMateTokenTheme(),
				logger: null,

				testHooks: new TextMateHighlightingSessionTestHooks
				{
					LineListCreated = lineList =>
					{
						createdLineList = lineList;
						throw new InvalidOperationException("Simulated failure after the resources were created.");
					},
				}
			)
		);

		Assert.IsNotNull(createdLineList);

		// The rollback disposed the model and, with it, the line list, so the list detached from the
		// document and later edits do not reach its snapshot.
		int lineCountBeforeTheEdit = createdLineList.GetNumberOfLines();

		editor.Document.Insert(0, "-- comment\n");

		Assert.AreEqual(lineCountBeforeTheEdit, createdLineList.GetNumberOfLines());
		Assert.AreEqual("local value = 1\n", createdLineList.GetLineTextIncludingTerminators(0).ToString());
		Assert.HasCount(editorTransformerCount, editor.TextArea.TextView.LineTransformers);
	}

	private sealed class NoOpTransformer : DocumentColorizingTransformer
	{
		protected override void ColorizeLine(DocumentLine line) { }
	}
}

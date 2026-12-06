using Nickelony.CodeKit.Editor.Editing;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Drives a controller whose source computes a set for an earlier text than the one the editor shows
/// when the set arrives.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SemanticTokensControllerCarryTests
{
	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of("a.lua");

	[TestMethod]
	public void LateSet_AfterTypingBeforeTheToken_PaintsAtTheShiftedOffsets()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();
			using SemanticTokensController controller = Create(editor, source, new SemanticTokensControllerHooks { Changes = changes.ChangeTracker });

			Brush? unstyledForeground = GetForegroundAt(editor, 0);

			// The server computed the set for "local value = 1", and the person typed in front of the word before the set arrived.
			long version = VersionOf(changes);

			editor.Document.Insert(0, "x ");
			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), version);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 8) == Brushes.Red);

			Assert.AreEqual(unstyledForeground, GetForegroundAt(editor, 6));
			Assert.AreEqual(Brushes.Red, GetForegroundAt(editor, 12));
			Assert.AreEqual(unstyledForeground, GetForegroundAt(editor, 13));
		}
	}

	[TestMethod]
	public void LateSet_AfterTypingInsideTheToken_ColorsTheTypedWord()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();
			using SemanticTokensController controller = Create(editor, source, new SemanticTokensControllerHooks { Changes = changes.ChangeTracker });

			long version = VersionOf(changes);

			editor.Document.Insert(8, "ri");
			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), version);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 6) == Brushes.Red);

			// "varilue" is the word being typed, and the set colors all of it.
			Assert.AreEqual(Brushes.Red, GetForegroundAt(editor, 12));
			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 13));
		}
	}

	[TestMethod]
	public void LateSet_AfterAnEditThatCrossesTheToken_ColorsTheOthersAndNotThatOne()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = other");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();
			using SemanticTokensController controller = Create(editor, source, new SemanticTokensControllerHooks { Changes = changes.ChangeTracker });

			long version = VersionOf(changes);

			// Removing "ue =" crosses the end of "value" and leaves "other" where it was, four characters earlier.
			editor.Document.Remove(9, 4);

			source.Raise(
				version,
				new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable),
				new SemanticToken(new TextRange(14, 5), SemanticTokenTypes.Variable)
			);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 10) == Brushes.Red);

			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 6));
			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 9));
			Assert.AreEqual(Brushes.Red, GetForegroundAt(editor, 14));
		}
	}

	[TestMethod]
	public void LateSet_AfterMoreChangesThanTheBound_IsDroppedAndTheTokensOnShowStay()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();

			using SemanticTokensController controller = Create(
				editor,
				source,
				new SemanticTokensControllerHooks { Changes = changes.ChangeTracker },
				new SemanticTokensControllerOptions { MaxMappedChanges = 2 }
			);

			// The set for the current text is shown first, and follows the typing that comes after it.
			source.Raise(new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable), VersionOf(changes));

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 0) == Brushes.Red);

			long lateVersion = VersionOf(changes);

			editor.Document.Insert(5, "1");
			editor.Document.Insert(5, "2");
			editor.Document.Insert(5, "3");

			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), lateVersion);
			DispatcherTestHelpers.PumpUntilIdle();

			// Three changes are past the bound of two, so the late set paints nowhere and the word that was shown keeps its color.
			Assert.AreEqual(Brushes.Red, GetForegroundAt(editor, 0));
			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 12));
		}
	}

	[TestMethod]
	public void Set_ForTheTextAsItIs_AndSetWithoutAVersion_ApplyAtTheirOffsets()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();
			using SemanticTokensController controller = Create(editor, source, new SemanticTokensControllerHooks { Changes = changes.ChangeTracker });

			editor.Document.Insert(0, "x ");

			// The set of the current version describes the text as it is.
			source.Raise(new SemanticToken(new TextRange(8, 5), SemanticTokenTypes.Variable), VersionOf(changes));

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 8) == Brushes.Red);

			// A source that numbers no document states none, and its set also describes the text as it is.
			source.Raise(new SemanticToken(new TextRange(0, 1), SemanticTokenTypes.Variable), version: null);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 0) == Brushes.Red);

			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 8));
		}
	}

	[TestMethod]
	public void LateSet_WithoutTheChangesOfTheText_ApplyAtItsOffsets()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		{
			var source = new RecordingSource();
			using SemanticTokensController controller = Create(editor, source, hooks: null);

			editor.Document.Insert(0, "x ");
			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), version: 0);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 6) == Brushes.Red);
		}
	}

	[TestMethod]
	public void LateSet_OfAVersionBeyondTheChanges_IsDropped()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();
			using SemanticTokensController controller = Create(editor, source, new SemanticTokensControllerHooks { Changes = changes.ChangeTracker });

			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), VersionOf(changes) + 5);
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 6));
		}
	}

	[TestMethod]
	public void LateSet_OfANumberTheVersionMapNames_IsCarriedFromTheVersionTheMapGives()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();
			List<long> asked = [];

			// The store numbered the text 40 when the tracker stood at the version it has now.
			long trackerVersionOfText = changes.ChangeTracker.Version;

			using SemanticTokensController controller = Create(
				editor,
				source,

				new SemanticTokensControllerHooks
				{
					Changes = changes.ChangeTracker,

					GetChangesVersion = number =>
					{
						asked.Add(number);
						return number == 40 ? trackerVersionOfText : null;
					},
				}
			);

			editor.Document.Insert(0, "x ");

			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), version: 40);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 8) == Brushes.Red);

			Assert.AreSequenceEqual([40L], asked);
			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 6));
			Assert.AreEqual(Brushes.Red, GetForegroundAt(editor, 12));
		}
	}

	[TestMethod]
	public void LateSet_OfANumberTheVersionMapDoesNotKnow_IsDroppedAndTheTokensOnShowStay()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();

			using SemanticTokensController controller = Create(
				editor,
				source,
				new SemanticTokensControllerHooks { Changes = changes.ChangeTracker, GetChangesVersion = static number => number == 40 ? 0L : null }
			);

			source.Raise(new SemanticToken(new TextRange(0, 5), SemanticTokenTypes.Variable), version: 40);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 0) == Brushes.Red);

			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), version: 41);
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.AreEqual(Brushes.Red, GetForegroundAt(editor, 0));
			Assert.AreNotEqual(Brushes.Red, GetForegroundAt(editor, 6));
		}
	}

	[TestMethod]
	public void Set_WithoutAVersion_AppliesWithoutAskingTheVersionMap()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("local value = 1");

		using (window)
		using (var changes = new EditorChangeTracker(editor.GetCodeEditor()))
		{
			var source = new RecordingSource();
			int asked = 0;

			using SemanticTokensController controller = Create(
				editor,
				source,

				new SemanticTokensControllerHooks
				{
					Changes = changes.ChangeTracker,

					GetChangesVersion = _ =>
					{
						asked++;
						return null;
					},
				}
			);

			source.Raise(new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable), version: null);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 6) == Brushes.Red);

			Assert.AreEqual(0, asked);
		}
	}

	[TestMethod]
	public void Create_WithARangeRequest_AsksForTheLinesOnShowBeforeAnySetArrives()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("one\ntwo\nthree");

		using (window)
		{
			editor.TextArea.TextView.EnsureVisualLines();

			var source = new RecordingSource();
			List<TextRange> requested = [];

			using SemanticTokensController controller = Create(
				editor,
				source,

				new SemanticTokensControllerHooks
				{
					RequestRangeAsync = (range, _) =>
					{
						requested.Add(range);
						return Task.CompletedTask;
					},
				},

				new SemanticTokensControllerOptions { RangeDebounceDelay = TimeSpan.Zero }
			);

			DispatcherTestHelpers.PumpUntil(() => requested.Count > 0);

			// The range comes first, and the set of the whole document that the source refreshes afterwards replaces what the range colored.
			Assert.AreEqual(new TextRange(0, 13), requested[0]);

			source.Raise(new SemanticToken(new TextRange(4, 3), SemanticTokenTypes.Variable), version: null);

			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 4) == Brushes.Red);
		}
	}

	[TestMethod]
	public void RangeRequest_AfterTheTextSettles_CancelsTheRequestItSupersedes()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("one\ntwo\nthree");

		using (window)
		{
			editor.TextArea.TextView.EnsureVisualLines();

			var source = new RecordingSource();
			List<(TextRange Range, CancellationToken Token)> requested = [];

			using SemanticTokensController controller = Create(
				editor,
				source,

				new SemanticTokensControllerHooks
				{
					// The request never completes by itself, so it is still in flight when the next one supersedes it.
					RequestRangeAsync = (range, token) =>
					{
						requested.Add((range, token));
						return Task.Delay(Timeout.Infinite, token);
					},
				},

				new SemanticTokensControllerOptions { RangeDebounceDelay = TimeSpan.Zero }
			);

			DispatcherTestHelpers.PumpUntil(() => requested.Count >= 1);

			int beforeTyping = requested.Count;

			editor.Document.Insert(3, "!");

			DispatcherTestHelpers.PumpUntil(() => requested.Count > beforeTyping);

			// The request that typing superseded is canceled, and the newest one asks for the text with the typed character.
			Assert.IsTrue(requested[beforeTyping - 1].Token.IsCancellationRequested);
			Assert.AreEqual(new TextRange(0, 14), requested[^1].Range);
			Assert.IsFalse(requested[^1].Token.IsCancellationRequested);

			controller.Dispose();

			Assert.IsTrue(requested[^1].Token.IsCancellationRequested);
		}
	}

	[TestMethod]
	public void RangeRequest_AfterAPushThatRedraws_AsksForNothingAgain()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("one\ntwo\nthree");

		using (window)
		{
			editor.TextArea.TextView.EnsureVisualLines();

			var source = new RecordingSource();
			List<TextRange> requested = [];

			using SemanticTokensController controller = Create(
				editor,
				source,

				new SemanticTokensControllerHooks
				{
					RequestRangeAsync = (range, _) =>
					{
						requested.Add(range);
						return Task.CompletedTask;
					},
				},

				new SemanticTokensControllerOptions { RangeDebounceDelay = TimeSpan.FromMilliseconds(50.0) }
			);

			DispatcherTestHelpers.PumpUntil(() => requested.Count > 0);
			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(300.0));

			int asked = requested.Count;

			// Each push colors a token, which redraws the line and reports a view change, with no edit and no scroll.
			source.Raise(new SemanticToken(new TextRange(4, 3), SemanticTokenTypes.Variable), version: null);
			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 4) == Brushes.Red);
			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(300.0));

			source.Raise(new SemanticToken(new TextRange(0, 3), SemanticTokenTypes.Variable), version: null);
			DispatcherTestHelpers.PumpUntil(() => GetForegroundAt(editor, 0) == Brushes.Red);
			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(300.0));

			Assert.HasCount(asked, requested);
		}
	}

	[TestMethod]
	public void RangeRequest_AfterAnEditThatKeepsTheLines_AsksAgain()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("one\ntwo\nthree");

		using (window)
		{
			editor.TextArea.TextView.EnsureVisualLines();

			var source = new RecordingSource();
			List<TextRange> requested = [];

			using SemanticTokensController controller = Create(
				editor,
				source,

				new SemanticTokensControllerHooks
				{
					RequestRangeAsync = (range, _) =>
					{
						requested.Add(range);
						return Task.CompletedTask;
					},
				},

				new SemanticTokensControllerOptions { RangeDebounceDelay = TimeSpan.FromMilliseconds(50.0) }
			);

			DispatcherTestHelpers.PumpUntil(() => requested.Count > 0);
			DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(300.0));

			int asked = requested.Count;

			// The edit keeps the length of the text, so the lines on show are the same ones and only the text differs.
			editor.Document.Replace(0, 1, "O");

			DispatcherTestHelpers.PumpUntil(() => requested.Count > asked);

			Assert.AreEqual(new TextRange(0, 13), requested[^1]);
		}
	}

	[TestMethod]
	public void RangeRequest_ThatFails_KeepsTheTokensOnShowAndIsContained()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("one\ntwo\nthree");

		using (window)
		{
			editor.TextArea.TextView.EnsureVisualLines();

			var source = new RecordingSource();
			int calls = 0;

			using SemanticTokensController controller = Create(
				editor,
				source,

				new SemanticTokensControllerHooks
				{
					RequestRangeAsync = (_, _) =>
					{
						calls++;
						return Task.FromException(new InvalidOperationException("The server failed."));
					},
				},

				new SemanticTokensControllerOptions { RangeDebounceDelay = TimeSpan.Zero }
			);

			source.Raise(new SemanticToken(new TextRange(4, 3), SemanticTokenTypes.Variable), version: null);

			DispatcherTestHelpers.PumpUntil(() => calls > 0 && GetForegroundAt(editor, 4) == Brushes.Red);
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.AreEqual(Brushes.Red, GetForegroundAt(editor, 4));
		}
	}

	private static long VersionOf(EditorChangeTracker changes) => changes.ChangeTracker.Version;

	private static SemanticTokensController Create(
		TextEditor editor,
		ISemanticTokensSource source,
		SemanticTokensControllerHooks? hooks,
		SemanticTokensControllerOptions? options = null
	)
	{
		return SemanticTokensControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri: s_documentUri,
			identityPolicy: new DocumentIdentityPolicy(),
			source,
			styleResolver: new StubSemanticTokenStyleResolver(),
			hooks,
			options
		);
	}

	// Reads the foreground of the element at an offset on any line, which the view lays out first.
	private static Brush? GetForegroundAt(TextEditor editor, int offset)
	{
		editor.TextArea.TextView.EnsureVisualLines();

		int lineNumber = editor.Document.GetLineByOffset(offset).LineNumber;

		VisualLine visualLine =
			editor.TextArea.TextView.GetVisualLine(lineNumber) ?? throw new InvalidOperationException($"Visual line {lineNumber} is not available.");

		int relativeOffset = offset - visualLine.FirstDocumentLine.Offset;

		foreach (VisualLineElement element in visualLine.Elements)
		{
			if (relativeOffset < element.DocumentLength)
				return element.TextRunProperties.ForegroundBrush;

			relativeOffset -= element.DocumentLength;
		}

		throw new InvalidOperationException($"No visual line element exists at offset {offset}.");
	}

	private sealed class RecordingSource : ISemanticTokensSource
	{
		public event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged;

		public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri) => SemanticTokensSnapshot.Empty;

		internal void Raise(SemanticToken token, long? version) => Raise(version, token);

		internal void Raise(long? version, params SemanticToken[] tokens) =>
			SemanticTokensChanged?.Invoke(this, new SemanticTokensChangedEventArgs(s_documentUri, tokens, version));
	}
}

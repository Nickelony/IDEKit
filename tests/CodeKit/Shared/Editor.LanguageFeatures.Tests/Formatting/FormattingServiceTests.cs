using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Formatting;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that a formatting provider's line and character edits are validated as one batch and applied
/// to the editor's document.
/// </summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class FormattingServiceTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("formatting-test.lua");

	private static readonly FormattingOptions s_options = new() { TabSize = 4, InsertSpaces = true };

	[TestMethod]
	public async Task FormatDocumentAsync_ProviderEdits_AreAppliedAsOneUndoStep()
	{
		TextEditor editor = TestHost.CreateEditor("local a = 1   \nlocal b = 2  \nlocal c = 3");
		editor.Document.UndoStack.ClearAll();

		var provider = new ScriptedFormattingProvider(_ =>
			Edits(
				new TextEdit(new TextPositionRange(new TextPosition(0, 11), new TextPosition(0, 14)), string.Empty),
				new TextEdit(new TextPositionRange(new TextPosition(1, 11), new TextPosition(1, 13)), string.Empty)
			)
		);

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options
		);

		Assert.AreEqual(FormattingOutcome.Applied, outcome);
		Assert.AreEqual("local a = 1\nlocal b = 2\nlocal c = 3", editor.Text);

		editor.Undo();
		Assert.AreEqual("local a = 1   \nlocal b = 2  \nlocal c = 3", editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_SendsTheDocumentTextAndTheOptions()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");
		FormattingRequest? seen = null;

		var provider = new ScriptedFormattingProvider(request =>
		{
			seen = request;
			return null;
		});

		await new FormattingService().FormatDocumentAsync(editor: editor.GetCodeEditor(), provider, DocumentUri, options: s_options);

		Assert.IsNotNull(seen);
		Assert.AreEqual(DocumentUri, seen.DocumentUri);
		Assert.AreEqual("print(1)", seen.DocumentText);
		Assert.AreSame(s_options, seen.Options);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_ADeclinedOrAnEmptyAnswer_HasNothingToApplyAndLeavesTheText()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");

		var declining = new ScriptedFormattingProvider(_ => null);
		var empty = new ScriptedFormattingProvider(_ => []);

		Assert.AreEqual(
			FormattingOutcome.NothingToApply,
			await new FormattingService().FormatDocumentAsync(editor: editor.GetCodeEditor(), declining, DocumentUri, options: s_options)
		);

		Assert.AreEqual(
			FormattingOutcome.NothingToApply,
			await new FormattingService().FormatDocumentAsync(editor: editor.GetCodeEditor(), empty, DocumentUri, options: s_options)
		);

		Assert.AreEqual("print(1)", editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_EditsBeforeTheCaret_MoveTheCaretWithItsText()
	{
		TextEditor editor = TestHost.CreateEditor("a   \nbcd");
		editor.CaretOffset = editor.Document.GetOffset(2, 3);

		var provider = new ScriptedFormattingProvider(_ =>
			Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 1), new TextPosition(0, 4)), string.Empty))
		);

		await new FormattingService().FormatDocumentAsync(editor: editor.GetCodeEditor(), provider, DocumentUri, options: s_options);

		Assert.AreEqual("a\nbcd", editor.Text);
		Assert.AreEqual(editor.Document.GetOffset(2, 3), editor.CaretOffset);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_DocumentChangedWhileTheProviderWorked_IsStaleAndKeepsTheUsersText()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");

		var provider = new ScriptedFormattingProvider(_ =>
		{
			editor.Document.Insert(0, "-- typed meanwhile\n");
			return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 5)), "PRINT"));
		});

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options
		);

		Assert.AreEqual(FormattingOutcome.Stale, outcome);
		Assert.AreEqual("-- typed meanwhile\nprint(1)", editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_TypingOnAnotherLineWithAChangeLog_AppliesTheEditsAtTheMovedOffsets()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)\nprint(2)");

		using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

		var provider = new ScriptedFormattingProvider(_ =>
		{
			editor.Document.Insert(0, "-- typed meanwhile\n");
			return Edits(new TextEdit(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 5)), "PRINT"));
		});

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options,
			editorTracker: changeTracker
		);

		Assert.AreEqual(FormattingOutcome.Applied, outcome);
		Assert.AreEqual("-- typed meanwhile\nprint(1)\nPRINT(2)", editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_TypingInsideAnEditWithAChangeLog_IsStaleAndKeepsTheUsersText()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");

		using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

		var provider = new ScriptedFormattingProvider(_ =>
		{
			editor.Document.Insert(2, "x");
			return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 5)), "PRINT"));
		});

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options,
			editorTracker: changeTracker
		);

		Assert.AreEqual(FormattingOutcome.Stale, outcome);
		Assert.AreEqual("prxint(1)", editor.Text);
	}

	[TestMethod]
	[DataRow(0, "xPRINT(1)")]
	[DataRow(5, "PRINTx(1)")]
	public async Task FormatDocumentAsync_TypingAtAnEndOfAnEditWithAChangeLog_StaysOutsideTheEdit(int typedAt, string expected)
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");

		using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

		var provider = new ScriptedFormattingProvider(_ =>
		{
			editor.Document.Insert(typedAt, "x");
			return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 5)), "PRINT"));
		});

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options,
			editorTracker: changeTracker
		);

		Assert.AreEqual(FormattingOutcome.Applied, outcome);
		Assert.AreEqual(expected, editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_ChangeLogThatMissedTheTyping_IsStale()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");

		EditorChangeTracker? changeTracker = null;

		try
		{
			var provider = new ScriptedFormattingProvider(_ =>
			{
				editor.Document.Insert(0, "-- typed meanwhile\n");

				// The tracker starts after the typing, so it cannot tell where the typing went.
				changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

				return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 5)), "PRINT"));
			});

			FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
				editor: editor.GetCodeEditor(),
				provider,
				DocumentUri,
				options: s_options,
				editorTracker: changeTracker
			);

			Assert.AreEqual(FormattingOutcome.Stale, outcome);
			Assert.AreEqual("-- typed meanwhile\nprint(1)", editor.Text);
		}
		finally
		{
			changeTracker?.Dispose();
		}
	}

	[TestMethod]
	public async Task FormatDocumentAsync_TokenCanceledBeforeTheCall_IsCanceledAndAsksNoProvider()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");
		bool asked = false;

		var provider = new ScriptedFormattingProvider(_ =>
		{
			asked = true;
			return null;
		});

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options,
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(FormattingOutcome.Canceled, outcome);
		Assert.IsFalse(asked);
		Assert.AreEqual("print(1)", editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_ProviderThrowsForTheCanceledToken_IsCanceledAndKeepsTheText()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");
		using var cancellation = new CancellationTokenSource();

		var provider = new ScriptedFormattingProvider(_ =>
		{
			cancellation.Cancel();
			throw new OperationCanceledException(cancellation.Token);
		});

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options,
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(FormattingOutcome.Canceled, outcome);
		Assert.AreEqual("print(1)", editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_TokenCanceledWhileAProviderIgnoredIt_IsCanceledAndAppliesNothing()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");
		using var cancellation = new CancellationTokenSource();

		var provider = new ScriptedFormattingProvider(_ =>
		{
			cancellation.Cancel();
			return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 5)), "PRINT"));
		});

		FormattingOutcome outcome = await new FormattingService().FormatDocumentAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			options: s_options,
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(FormattingOutcome.Canceled, outcome);
		Assert.AreEqual("print(1)", editor.Text);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_ProviderThrowsForAnotherToken_Propagates()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");
		using var foreign = new CancellationTokenSource();
		await foreign.CancelAsync();
		var provider = new ScriptedFormattingProvider(_ => throw new OperationCanceledException(foreign.Token));

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
			new FormattingService().FormatDocumentAsync(editor: editor.GetCodeEditor(), provider, DocumentUri, options: s_options)
		);
	}

	[TestMethod]
	public async Task FormatDocumentAsync_NullArguments_Throw()
	{
		TextEditor editor = TestHost.CreateEditor("print(1)");

		var service = new FormattingService();
		var provider = new ScriptedFormattingProvider(_ => null);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			service.FormatDocumentAsync(editor: null!, provider, DocumentUri, options: s_options)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			service.FormatDocumentAsync(editor: editor.GetCodeEditor(), provider: null!, DocumentUri, options: s_options)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			service.FormatDocumentAsync(editor: editor.GetCodeEditor(), provider, DocumentUri, options: null!)
		);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			service.FormatDocumentAsync(editor: editor.GetCodeEditor(), provider, documentUri: TestDocumentUris.Of(" "), options: s_options)
		);
	}

	private static IReadOnlyList<TextEdit> Edits(params TextEdit[] edits) => edits;

	private sealed class ScriptedFormattingProvider(Func<FormattingRequest, IReadOnlyList<TextEdit>?> answer) : IFormattingProvider
	{
		public Task<IReadOnlyList<TextEdit>?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult(answer(request));
	}
}

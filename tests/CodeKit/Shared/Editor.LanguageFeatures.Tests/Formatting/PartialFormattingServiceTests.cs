using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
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
using Nickelony.CodeKit.LanguageFeatures.Wpf.Formatting;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the range and on-type formatting of the editor binding: what the requests carry, how an answer lands,
/// and when it is dropped.
/// </summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class PartialFormattingServiceTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("partial-formatting-test.lua");

	private static readonly FormattingOptions s_options = new() { TabSize = 2, InsertSpaces = true };

	[TestMethod]
	public async Task FormatRangeAsync_SendsTheRangeAndAppliesTheAnswerAsOneUndoStep()
	{
		TextEditor editor = TestHost.CreateEditor("a   \nb  \nc  ");
		editor.Document.UndoStack.ClearAll();
		RangeFormattingRequest? seen = null;

		var provider = new ScriptedProvider(rangeAnswer: request =>
		{
			seen = request;

			return Edits(
				new TextEdit(new TextPositionRange(new TextPosition(1, 1), new TextPosition(1, 3)), string.Empty),
				new TextEdit(new TextPositionRange(new TextPosition(2, 1), new TextPosition(2, 3)), string.Empty)
			);
		});

		// The range covers the last two lines.
		FormattingOutcome outcome = await new FormattingService().FormatRangeAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			range: new TextRange(5, 7),
			options: s_options
		);

		Assert.AreEqual(FormattingOutcome.Applied, outcome);
		Assert.AreEqual("a   \nb\nc", editor.Text);
		Assert.IsNotNull(seen);
		Assert.AreEqual(new TextRange(5, 7), seen.Range);
		Assert.AreEqual("a   \nb  \nc  ", seen.DocumentText);
		Assert.AreSame(s_options, seen.Options);

		editor.Undo();
		Assert.AreEqual("a   \nb  \nc  ", editor.Text);
	}

	[TestMethod]
	public async Task FormatRangeAsync_ARangeOutsideTheDocument_Throws()
	{
		TextEditor editor = TestHost.CreateEditor("abc");

		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
			new FormattingService().FormatRangeAsync(
				editor: editor.GetCodeEditor(),
				provider: new ScriptedProvider(),
				DocumentUri,
				range: new TextRange(2, 5),
				options: s_options
			)
		);
	}

	[TestMethod]
	public async Task FormatOnTypeAsync_SendsTheTextAndTheCaretAfterTheTypedCharacter_AndAppliesAsOneUndoStep()
	{
		TextEditor editor = TestHost.CreateEditor("if x then}");
		editor.CaretOffset = 10;
		editor.Document.UndoStack.ClearAll();
		OnTypeFormattingRequest? seen = null;

		var provider = new ScriptedProvider(onTypeAnswer: request =>
		{
			seen = request;
			return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 9), new TextPosition(0, 9)), "\n"));
		});

		FormattingOutcome outcome = await new FormattingService().FormatOnTypeAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			triggerCharacter: '}',
			options: s_options
		);

		Assert.AreEqual(FormattingOutcome.Applied, outcome);
		Assert.AreEqual("if x then\n}", editor.Text);
		Assert.IsNotNull(seen);
		Assert.AreEqual('}', seen.TriggerCharacter);
		Assert.AreEqual(10, seen.CaretOffset);
		Assert.AreEqual("if x then}", seen.DocumentText);

		editor.Undo();
		Assert.AreEqual("if x then}", editor.Text);
	}

	[TestMethod]
	public async Task FormatOnTypeAsync_AnAnswerForTextTheDocumentMovedOnFrom_IsDropped()
	{
		TextEditor editor = TestHost.CreateEditor("x}");
		editor.CaretOffset = 2;

		// The user types again while the provider works, so the positions of the edit describe text that is gone.
		var provider = new ScriptedProvider(onTypeAnswer: _ =>
		{
			editor.Document.Insert(0, "yy");
			return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 1), new TextPosition(0, 1)), "\n"));
		});

		FormattingOutcome outcome = await new FormattingService().FormatOnTypeAsync(
			editor: editor.GetCodeEditor(),
			provider,
			DocumentUri,
			triggerCharacter: '}',
			options: s_options
		);

		Assert.AreEqual(FormattingOutcome.Stale, outcome);
		Assert.AreEqual("yyx}", editor.Text);
	}

	[TestMethod]
	public async Task FormatOnTypeAsync_ACanceledToken_ReportsCanceledWithoutAskingTheProvider()
	{
		TextEditor editor = TestHost.CreateEditor("x}");
		int asked = 0;

		var provider = new ScriptedProvider(onTypeAnswer: _ =>
		{
			asked++;
			return null;
		});

		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		Assert.AreEqual(
			FormattingOutcome.Canceled,

			await new FormattingService().FormatOnTypeAsync(
				editor: editor.GetCodeEditor(),
				provider,
				DocumentUri,
				triggerCharacter: '}',
				options: s_options,
				cancellationToken: canceled.Token
			)
		);

		Assert.AreEqual(0, asked);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_AsksOnlyWhenATriggerCharacterIsTyped_AndAppliesTheAnswerAfterIt()
	{
		TextEditor editor = TestHost.CreateEditor("if x then");
		editor.CaretOffset = 9;
		List<OnTypeFormattingRequest> asked = [];

		var provider = new ScriptedProvider(
			triggerCharacters: ['}'],

			onTypeAnswer: request =>
			{
				asked.Add(request);
				return Edits(new TextEdit(new TextPositionRange(new TextPosition(0, 9), new TextPosition(0, 9)), "\n"));
			}
		);

		using IDisposable subscription = new FormattingService().AttachOnTypeFormatting(
			editor,
			DocumentUri,
			provider,
			optionsFactory: () => s_options
		);

		editor.TextArea.PerformTextInput("a");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(asked);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => asked.Count == 1 && editor.Text.Contains('\n', StringComparison.Ordinal));

		OnTypeFormattingRequest request = Assert.ContainsSingle(asked);

		Assert.AreEqual('}', request.TriggerCharacter);
		Assert.AreEqual("if x thena}", request.DocumentText);
		Assert.AreEqual(11, request.CaretOffset);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_ALaterTrigger_CancelsTheRequestOfTheEarlierOne()
	{
		TextEditor editor = TestHost.CreateEditor(string.Empty);
		List<CancellationToken> tokens = [];

		var provider = new ScriptedProvider(
			triggerCharacters: ['}'],

			onTypeAnswerAsync: (_, token) =>
			{
				tokens.Add(token);
				return new TaskCompletionSource<IReadOnlyList<TextEdit>?>().Task;
			}
		);

		using IDisposable subscription = new FormattingService().AttachOnTypeFormatting(
			editor,
			DocumentUri,
			provider,
			optionsFactory: () => s_options
		);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => tokens.Count == 1);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => tokens.Count == 2);

		Assert.IsTrue(tokens[0].IsCancellationRequested);
		Assert.IsFalse(tokens[1].IsCancellationRequested);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_AfterDisposal_AsksNothing_AndCancelsTheRequestInFlight()
	{
		TextEditor editor = TestHost.CreateEditor(string.Empty);
		List<CancellationToken> tokens = [];

		var provider = new ScriptedProvider(
			triggerCharacters: ['}'],

			onTypeAnswerAsync: (_, token) =>
			{
				tokens.Add(token);
				return new TaskCompletionSource<IReadOnlyList<TextEdit>?>().Task;
			}
		);

		IDisposable subscription = new FormattingService().AttachOnTypeFormatting(editor, DocumentUri, provider, optionsFactory: () => s_options);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => tokens.Count == 1);

		subscription.Dispose();
		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, tokens);
		Assert.IsTrue(tokens[0].IsCancellationRequested);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_AProviderWithoutTriggerCharacters_AsksNothing()
	{
		TextEditor editor = TestHost.CreateEditor(string.Empty);
		int asked = 0;

		var provider = new ScriptedProvider(onTypeAnswer: _ =>
		{
			asked++;
			return null;
		});

		using IDisposable subscription = new FormattingService().AttachOnTypeFormatting(
			editor,
			DocumentUri,
			provider,
			optionsFactory: () => s_options
		);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(0, asked);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_AFaultOfTheProvider_GoesToTheCallbackAndKeepsTheSessionAlive()
	{
		TextEditor editor = TestHost.CreateEditor(string.Empty);
		List<Exception> faults = [];
		int asked = 0;

		var provider = new ScriptedProvider(
			triggerCharacters: ['}'],

			onTypeAnswer: _ =>
			{
				asked++;
				throw new InvalidOperationException("The provider failed.");
			}
		);

		using IDisposable subscription = new FormattingService().AttachOnTypeFormatting(
			editor,
			DocumentUri,
			provider,
			optionsFactory: () => s_options,
			reportFault: faults.Add
		);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => faults.Count == 1);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => faults.Count == 2);

		Assert.AreEqual(2, asked);
		Assert.AreEqual("The provider failed.", faults[0].Message);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_AFaultOfTheProviderWithoutACallback_IsLoggedAsAWarning()
	{
		TextEditor editor = TestHost.CreateEditor(string.Empty);
		var logger = new RecordingLogger();

		var provider = new ScriptedProvider(
			triggerCharacters: ['}'],
			onTypeAnswer: _ => throw new InvalidOperationException("The provider failed.")
		);

		using IDisposable subscription = new FormattingService().AttachOnTypeFormatting(
			editor,
			DocumentUri,
			provider,
			optionsFactory: () => s_options,
			logger
		);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => logger.Entries.Count == 1);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries);

		Assert.AreEqual(1170, entry.EventId.Id);
		Assert.AreEqual("OnTypeFormattingFailed", entry.EventId.Name);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.AreEqual("The provider failed.", entry.ExceptionMessage);
		Assert.Contains("}", entry.Message);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_AFaultOfTheProviderWithACallback_IsNotLogged()
	{
		TextEditor editor = TestHost.CreateEditor(string.Empty);
		var logger = new RecordingLogger();
		List<Exception> faults = [];

		var provider = new ScriptedProvider(
			triggerCharacters: ['}'],
			onTypeAnswer: _ => throw new InvalidOperationException("The provider failed.")
		);

		using IDisposable subscription = new FormattingService().AttachOnTypeFormatting(
			editor,
			DocumentUri,
			provider,
			optionsFactory: () => s_options,
			logger,
			reportFault: faults.Add
		);

		editor.TextArea.PerformTextInput("}");
		DispatcherTestHelpers.PumpUntil(() => faults.Count == 1);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void AttachOnTypeFormatting_RejectsMissingArguments()
	{
		TextEditor editor = TestHost.CreateEditor(string.Empty);

		var service = new FormattingService();
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			service.AttachOnTypeFormatting(editor: null!, DocumentUri, provider, optionsFactory: () => s_options)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			service.AttachOnTypeFormatting(editor, DocumentUri, provider: null!, optionsFactory: () => s_options)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			service.AttachOnTypeFormatting(editor, documentUri: null!, provider, optionsFactory: () => s_options)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => service.AttachOnTypeFormatting(editor, DocumentUri, provider, optionsFactory: null!));
	}

	private static IReadOnlyList<TextEdit> Edits(params TextEdit[] edits) => edits;

	private sealed class ScriptedProvider(
		Func<RangeFormattingRequest, IReadOnlyList<TextEdit>?>? rangeAnswer = null,
		Func<OnTypeFormattingRequest, IReadOnlyList<TextEdit>?>? onTypeAnswer = null,
		Func<OnTypeFormattingRequest, CancellationToken, Task<IReadOnlyList<TextEdit>?>>? onTypeAnswerAsync = null,
		IReadOnlyList<char>? triggerCharacters = null
	) : IRangeFormattingProvider, IOnTypeFormattingProvider, IOnTypeFormattingTriggerCharacters
	{
		public IReadOnlyList<char> TriggerCharacters => triggerCharacters ?? [];

		public Task<IReadOnlyList<TextEdit>?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult(rangeAnswer?.Invoke(request));

		public Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default) =>
			onTypeAnswerAsync is not null ? onTypeAnswerAsync(request, cancellationToken) : Task.FromResult(onTypeAnswer?.Invoke(request));
	}
}

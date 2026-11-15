using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Navigation;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Navigation;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CodeEditorDefinitionExtensionsTests
{
	private const int CaretBeforeTheJump = 5;

	private static readonly DocumentUri s_elsewhere = TestDocumentUris.Of("elsewhere.txt");

	[TestMethod]
	public Task GoToDefinitionAsync_InTheDocument_RecordsAJumpFromTheCaretItLeft()
	{
		return AssertRecordsAJumpAsync(editor =>
			editor.GoToDefinitionAsync(
				DocumentUri,
				provider: new StubDefinitionProvider(LocationAt(3, 8)),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			)
		);
	}

	[TestMethod]
	public Task GoToTypeDefinitionAsync_InTheDocument_RecordsAJumpFromTheCaretItLeft()
	{
		return AssertRecordsAJumpAsync(editor =>
			editor.GoToTypeDefinitionAsync(
				DocumentUri,
				provider: new RelatedProvider(single: LocationAt(3, 8)),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			)
		);
	}

	[TestMethod]
	public Task GoToDeclarationAsync_InTheDocument_RecordsAJumpFromTheCaretItLeft()
	{
		return AssertRecordsAJumpAsync(editor =>
			editor.GoToDeclarationAsync(
				DocumentUri,
				provider: new RelatedProvider(single: LocationAt(3, 8)),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			)
		);
	}

	[TestMethod]
	public Task GoToImplementationAsync_ExactlyOneLocation_RecordsAJumpFromTheCaretItLeft()
	{
		return AssertRecordsAJumpAsync(async editor =>
		{
			IReadOnlyList<DefinitionLocation> locations = await editor.GoToImplementationAsync(
				DocumentUri,
				provider: new RelatedProvider(many: [LocationAt(3, 8)]),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			);

			return locations.Count == 1;
		});
	}

	[TestMethod]
	public Task GoToDefinitionByHoverAsync_InTheDocument_RecordsAJumpFromTheCaretItLeft()
	{
		return AssertRecordsAJumpAsync(editor =>
			GoToDefinitionByHoverAsync(
				editor,
				definitionProvider: new StubDefinitionProvider(LocationAt(3, 8)),
				hoverProvider: new StubHoverProvider(CreateHoverInfo()),
				offset: 0
			)
		);
	}

	[TestMethod]
	public Task GoToDefinitionBySymbolAsync_InTheDocument_RecordsAJumpFromTheCaretItLeft() =>
		AssertRecordsAJumpAsync(editor => GoToDefinitionBySymbolAsync(editor, new StubDefinitionProvider(LocationAt(3, 8)), "charlie"));

	[TestMethod]
	public async Task GoToImplementationAsync_SeveralLocations_LeavesTheHistoryAsItWas()
	{
		using JumpSetup setup = JumpSetup.Create();

		IReadOnlyList<DefinitionLocation> locations = await setup.Editor.GoToImplementationAsync(
			DocumentUri,
			provider: new RelatedProvider(many: [LocationAt(2, documentUri: DocumentUri), LocationAt(3, documentUri: DocumentUri)]),
			offset: 0,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.HasCount(2, locations);
		setup.AssertUntouched();
	}

	[TestMethod]
	public async Task GoToDefinitionAsync_WithoutALocation_LeavesTheHistoryAsItWas()
	{
		using JumpSetup setup = JumpSetup.Create();

		Assert.IsFalse(
			await setup.Editor.GoToDefinitionAsync(
				DocumentUri,
				provider: new StubDefinitionProvider(null),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			)
		);

		Assert.AreEqual(CaretBeforeTheJump, setup.Engine.CaretOffset);
		setup.AssertUntouched();
	}

	[TestMethod]
	public async Task GoToDefinitionAsync_ACrossFileLocationWithoutACallback_LeavesTheHistoryAsItWas()
	{
		using JumpSetup setup = JumpSetup.Create();

		Assert.IsFalse(
			await setup.Editor.GoToDefinitionAsync(
				DocumentUri,
				provider: new StubDefinitionProvider(LocationAt(2, documentUri: TestDocumentUris.Of("other.txt"))),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			)
		);

		setup.AssertUntouched();
	}

	[TestMethod]
	public async Task GoToDefinitionAsync_ACrossFileLocation_BeginsTheJumpBeforeTheCallbackAndRecordsItWhenTheCallbackShowsTheDocument()
	{
		using JumpSetup setup = JumpSetup.Create();
		bool jumpWasPendingInTheCallback = false;

		bool navigated = await setup.Editor.GoToDefinitionAsync(
			DocumentUri,
			provider: new StubDefinitionProvider(LocationAt(2, documentUri: TestDocumentUris.Of("other.txt"))),
			offset: 0,

			tryNavigateCrossFileDefinitionAsync: (_, _) =>
			{
				// The step is pending while the host opens the other document, so no second jump can begin.
				jumpWasPendingInTheCallback = setup.Editor.BeginJump(DocumentUri) is null;
				return Task.FromResult(true);
			},

			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(navigated);
		Assert.IsTrue(jumpWasPendingInTheCallback);
		Assert.AreEqual(CaretBeforeTheJump, setup.PlaceBeforeTheJump()?.CaretOffset);
	}

	[TestMethod]
	public async Task GoToDefinitionAsync_ACrossFileCallbackThatShowsNothing_LeavesTheHistoryAsItWas()
	{
		using JumpSetup setup = JumpSetup.Create();

		Assert.IsFalse(
			await setup.Editor.GoToDefinitionAsync(
				DocumentUri,
				provider: new StubDefinitionProvider(LocationAt(2, documentUri: TestDocumentUris.Of("other.txt"))),
				offset: 0,
				tryNavigateCrossFileDefinitionAsync: (_, _) => Task.FromResult(false),
				cancellationToken: TestContext.CancellationToken
			)
		);

		setup.AssertUntouched();
	}

	[TestMethod]
	public async Task GoToDefinitionAsync_ACrossFileCallbackThatThrows_EndsTheJumpWithoutARecord()
	{
		using JumpSetup setup = JumpSetup.Create();

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			setup.Editor.GoToDefinitionAsync(
				DocumentUri,
				provider: new StubDefinitionProvider(LocationAt(2, documentUri: TestDocumentUris.Of("other.txt"))),
				offset: 0,
				tryNavigateCrossFileDefinitionAsync: (_, _) => throw new InvalidOperationException("The document cannot be opened."),
				cancellationToken: TestContext.CancellationToken
			)
		);

		setup.AssertUntouched();
	}

	[TestMethod]
	public async Task GoToDefinitionAsync_ACrossFileCallbackThatReturnsNoTask_EndsTheJumpWithoutARecord()
	{
		using JumpSetup setup = JumpSetup.Create();

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			setup.Editor.GoToDefinitionAsync(
				DocumentUri,
				provider: new StubDefinitionProvider(LocationAt(2, documentUri: TestDocumentUris.Of("other.txt"))),
				offset: 0,
				tryNavigateCrossFileDefinitionAsync: (_, _) => null!,
				cancellationToken: TestContext.CancellationToken
			)
		);

		setup.AssertUntouched();
	}

	[TestMethod]
	public void GoToDefinitionAsync_DocumentReplacedWhileTheProviderRuns_LeavesTheHistoryAsItWas()
	{
		using JumpSetup setup = JumpSetup.Create();
		var answer = new TaskCompletionSource<DefinitionLocation?>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> navigation = setup.Editor.GoToDefinitionAsync(
			DocumentUri,
			provider: new ScriptedDefinitionProvider((_, _) => answer.Task),
			offset: 0,
			cancellationToken: TestContext.CancellationToken
		);

		setup.Engine.Document = new TextDocument("other gamma = 4\nother delta = 5\nother epsilon = 6");
		answer.SetResult(LocationAt(2, 8));

		DispatcherTestHelpers.PumpUntil(() => navigation.IsCompleted);

		Assert.IsFalse(navigation.GetAwaiter().GetResult());
		setup.AssertUntouched();
	}

	[TestMethod]
	public void GoToDefinitionAsync_TokenCanceledWhileTheProviderRuns_LeavesTheHistoryAsItWas()
	{
		using JumpSetup setup = JumpSetup.Create();

		var answer = new TaskCompletionSource<DefinitionLocation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var cancellation = new CancellationTokenSource();

		Task<bool> navigation = setup.Editor.GoToDefinitionAsync(
			DocumentUri,
			provider: new ScriptedDefinitionProvider((_, _) => answer.Task),
			offset: 0,
			cancellationToken: cancellation.Token
		);

		cancellation.Cancel();
		answer.SetResult(LocationAt(3, 8));

		DispatcherTestHelpers.PumpUntil(() => navigation.IsCompleted);

		Assert.IsTrue(navigation.IsCanceled);
		setup.AssertUntouched();
	}

	[TestMethod]
	public async Task GoToDefinitionAsync_WithoutAnAttachedHistory_StillNavigates()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();

		using (hostWindow)
		{
			Assert.IsTrue(
				await editor.GetCodeEditor().GoToDefinitionAsync(
					DocumentUri,
					provider: new StubDefinitionProvider(LocationAt(3, 8)),
					offset: 0,
					cancellationToken: TestContext.CancellationToken
				)
			);

			Assert.AreEqual(DocumentText.IndexOf("charlie", StringComparison.Ordinal), editor.CaretOffset);
		}
	}

	private async Task AssertRecordsAJumpAsync(Func<CodeEditor, Task<bool>> goToAsync)
	{
		using JumpSetup setup = JumpSetup.Create();

		Assert.IsTrue(await goToAsync(setup.Editor));
		Assert.AreEqual(DocumentText.IndexOf("charlie", StringComparison.Ordinal), setup.Engine.CaretOffset);

		NavigationLocation? place = setup.PlaceBeforeTheJump();

		Assert.AreEqual(CaretBeforeTheJump, place?.CaretOffset);
		Assert.AreEqual(DocumentUri, place?.DocumentUri);
	}

	// A hosted editor with the caret at CaretBeforeTheJump and a history attached to it, which counts how often the availability changed.
	private sealed class JumpSetup : IDisposable
	{
		private readonly HostWindow _hostWindow;
		private readonly IDisposable _attachment;

		private int _availabilityChangedCount;

		private JumpSetup(TextEditor engine, HostWindow hostWindow)
		{
			Engine = engine;
			Editor = engine.GetCodeEditor();
			History = new NavigationHistory();

			_hostWindow = hostWindow;
			_attachment = Editor.AttachNavigationHistory(History);

			History.AvailabilityChanged += (_, _) => _availabilityChangedCount++;
			engine.CaretOffset = CaretBeforeTheJump;
		}

		internal TextEditor Engine { get; }

		internal CodeEditor Editor { get; }

		internal NavigationHistory History { get; }

		internal static JumpSetup Create()
		{
			(TextEditor engine, HostWindow hostWindow) = CreateHostedEditor();
			return new JumpSetup(engine, hostWindow);
		}

		/// <summary>Reads the place the latest jump left from the back list, without changing the history.</summary>
		internal NavigationLocation? PlaceBeforeTheJump()
		{
			using NavigationStep? back = History.BeginBack(new NavigationLocation(DocumentUri: s_elsewhere, CaretOffset: 0, Selection: default, PreferredDocumentLine: null));
			return back?.Target;
		}

		/// <summary>Asserts that nothing was recorded and that no step is pending, so the next jump can begin.</summary>
		internal void AssertUntouched()
		{
			Assert.IsFalse(History.CanGoBack);
			Assert.IsFalse(History.CanGoForward);
			Assert.AreEqual(0, _availabilityChangedCount);

			using NavigationStep? next = Editor.BeginJump(DocumentUri);

			Assert.IsNotNull(next, "The navigation ended its step, so a later jump can begin.");
		}

		public void Dispose()
		{
			_attachment.Dispose();
			_hostWindow.Dispose();
		}
	}
}

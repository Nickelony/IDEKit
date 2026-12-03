using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class SemanticTokensControllerFactoryTests
{
	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of("a.lua");

	[TestMethod]
	public void Create_AddsTheColorizerAndSubscribesToTheSource()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		var source = new RecordingSource();

		using SemanticTokensController controller = Create(editor, source);

		Assert.IsTrue(editor.TextArea.TextView.LineTransformers.Contains(controller.Colorizer));
		Assert.AreEqual(1, source.HandlerCount);
	}

	[TestMethod]
	public void Create_TokensTheSourceHoldsAlready_AreColoredByTheFirstDelivery()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		SemanticToken[] tokens = [new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable)];

		var source = new RecordingSource { Current = tokens };

		using SemanticTokensController controller = Create(editor, source);

		// The first delivery applies the set on the dispatcher, so pushing it again is a repeat once it ran.
		DispatcherTestHelpers.PumpUntil(() => !controller.Colorizer.SetTokens(tokens));
	}

	[TestMethod]
	public void Create_APushForTheDocument_IsColored()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		SemanticToken[] tokens = [new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable)];

		var source = new RecordingSource();

		using SemanticTokensController controller = Create(editor, source);

		source.Raise(s_documentUri, tokens);

		DispatcherTestHelpers.PumpUntil(() => !controller.Colorizer.SetTokens(tokens));
	}

	[TestMethod]
	public void Dispose_RemovesTheColorizerAndStopsListeningAndIsIdempotent()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		var source = new RecordingSource();
		SemanticTokensController controller = Create(editor, source);

		controller.Dispose();
		controller.Dispose();

		Assert.IsFalse(editor.TextArea.TextView.LineTransformers.Contains(controller.Colorizer));
		Assert.AreEqual(0, source.HandlerCount);
	}

	[TestMethod]
	public void Dispose_ADeliveryThatWasQueuedBeforeIt_ColorsNothingAfterwards()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		SemanticToken[] tokens = [new SemanticToken(new TextRange(6, 5), SemanticTokenTypes.Variable)];

		var source = new RecordingSource { Current = tokens };

		// The first delivery is queued on the dispatcher when the controller is created.
		SemanticTokensController controller = Create(editor, source);

		controller.Dispose();
		DispatcherTestHelpers.PumpUntilIdle();

		// A set that nothing applied is not a repeat.
		Assert.IsTrue(controller.Colorizer.SetTokens(tokens));
	}

	[TestMethod]
	public void Dispose_OnAnotherThread_ThrowsAndLeavesTheControllerToBeDisposedOnTheTextAreasThread()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		var source = new RecordingSource();
		SemanticTokensController controller = Create(editor, source);

		Assert.IsInstanceOfType<InvalidOperationException>(TestThreads.CaptureFailure(controller.Dispose));

		// The refused call changed nothing, so the call on the right thread still retires the controller.
		Assert.IsTrue(editor.TextArea.TextView.LineTransformers.Contains(controller.Colorizer));
		Assert.AreEqual(1, source.HandlerCount);

		controller.Dispose();

		Assert.IsFalse(editor.TextArea.TextView.LineTransformers.Contains(controller.Colorizer));
		Assert.AreEqual(0, source.HandlerCount);
	}

	[TestMethod]
	public void DocumentSwap_RetiresTheController()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		var source = new RecordingSource();

		using SemanticTokensController controller = Create(editor, source);

		editor.Document = new TextDocument("other text");

		Assert.IsFalse(editor.TextArea.TextView.LineTransformers.Contains(controller.Colorizer));
		Assert.AreEqual(0, source.HandlerCount);
	}

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		TextEditor editor = TestHost.CreateEditor("local value = 1");
		var source = new RecordingSource();

		var resolver = new StubSemanticTokenStyleResolver();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SemanticTokensControllerFactory.Create(
				textArea: null!,
				documentUri: s_documentUri,
				identityPolicy: new DocumentIdentityPolicy(),
				source,
				styleResolver: resolver
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SemanticTokensControllerFactory.Create(
				textArea: editor.TextArea,
				documentUri: null!,
				identityPolicy: new DocumentIdentityPolicy(),
				source,
				styleResolver: resolver
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SemanticTokensControllerFactory.Create(
				textArea: editor.TextArea,
				documentUri: s_documentUri,
				identityPolicy: new DocumentIdentityPolicy(),
				source: null!,
				styleResolver: resolver
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SemanticTokensControllerFactory.Create(
				textArea: editor.TextArea,
				documentUri: s_documentUri,
				identityPolicy: new DocumentIdentityPolicy(),
				source,
				styleResolver: null!
			)
		);
	}

	private static SemanticTokensController Create(TextEditor editor, ISemanticTokensSource source)
	{
		return SemanticTokensControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri: s_documentUri,
			identityPolicy: new DocumentIdentityPolicy(),
			source,
			styleResolver: new StubSemanticTokenStyleResolver()
		);
	}

	private sealed class RecordingSource : ISemanticTokensSource
	{
		public event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged;

		internal IReadOnlyList<SemanticToken> Current { get; init; } = [];

		internal int HandlerCount => SemanticTokensChanged?.GetInvocationList().Length ?? 0;

		public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri) => new(Current, version: null);

		internal void Raise(DocumentUri documentUri, IReadOnlyList<SemanticToken> tokens) =>
			SemanticTokensChanged?.Invoke(this, new SemanticTokensChangedEventArgs(documentUri, tokens, version: null));
	}
}

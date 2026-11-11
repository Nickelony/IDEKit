using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class SemanticTokensSourceExtensionsTests
{
	[TestMethod]
	public void Subscribe_DeliversTheCurrentTokensFirst_ThenTheUpdatesOfTheDocumentOnly()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var current = new SemanticToken(new TextRange(0, 5), "function");
		var updated = new SemanticToken(new TextRange(6, 5), "variable");
		var source = new RecordingSemanticTokensSource(current);

		List<IReadOnlyList<SemanticToken>> delivered = [];

		using IDisposable subscription = source.Subscribe(TestDocumentUris.Of("a.lua"), dispatcher, delivered.Add);

		source.Raise(TestDocumentUris.Of("b.lua"), [current]);
		source.Raise(TestDocumentUris.Of("a.lua"), [updated]);

		dispatcher.PumpUntilIdle();

		Assert.HasCount(2, delivered);
		Assert.AreEqual(current, delivered[0].Single());
		Assert.AreEqual(updated, delivered[1].Single());
	}

	[TestMethod]
	public void Subscribe_WhenTheCurrentReadThrows_RemovesItsHandlerAndRethrows()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var source = new RecordingSemanticTokensSource(new SemanticToken(new TextRange(0, 5), "function"))
		{
			ReadFailure = new InvalidOperationException("The source failed."),
		};

		Assert.ThrowsExactly<InvalidOperationException>(() => source.Subscribe(TestDocumentUris.Of("a.lua"), dispatcher, static _ => { }));
		Assert.AreEqual(0, source.HandlerCount);
	}

	private sealed class RecordingSemanticTokensSource(SemanticToken current) : ISemanticTokensSource
	{
		public event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated;

		internal Exception? ReadFailure { get; init; }

		internal int HandlerCount => SemanticTokensUpdated?.GetInvocationList().Length ?? 0;

		public IReadOnlyList<SemanticToken> GetSemanticTokens(DocumentUri documentUri)
		{
			if (ReadFailure is { } failure)
				throw failure;

			return documentUri == TestDocumentUris.Of("a.lua") ? [current] : [];
		}

		public int GetSemanticTokensVersion(DocumentUri documentUri) => 0;

		internal void Raise(DocumentUri documentUri, IReadOnlyList<SemanticToken> tokens) =>
			SemanticTokensUpdated?.Invoke(this, new SemanticTokensUpdatedEventArgs(documentUri, tokens, version: 1));
	}
}

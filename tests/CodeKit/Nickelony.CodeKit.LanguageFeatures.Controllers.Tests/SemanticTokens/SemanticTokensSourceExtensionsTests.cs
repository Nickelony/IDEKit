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
		var source = new RecordingSemanticTokensSource(current) { CurrentVersion = 4 };

		List<(IReadOnlyList<SemanticToken> Tokens, long Version)> delivered = [];

		using IDisposable subscription = source.Subscribe(documentUri: TestDocumentUris.Of("a.lua"), identity: new DocumentIdentityPolicy(), dispatcher, onChanged: (tokens, version) => delivered.Add((tokens, version)));

		source.Raise(TestDocumentUris.Of("b.lua"), [current], version: 9);
		source.Raise(TestDocumentUris.Of("a.lua"), [updated], version: 7);

		dispatcher.PumpUntilIdle();

		Assert.HasCount(2, delivered);
		Assert.AreEqual(current, delivered[0].Tokens.Single());
		Assert.AreEqual(4, delivered[0].Version);
		Assert.AreEqual(updated, delivered[1].Tokens.Single());
		Assert.AreEqual(7, delivered[1].Version);
	}

	[TestMethod]
	public void Subscribe_WhenAStoreLandsBetweenTheReadsOfTheCurrentPair_ReadsThePairAgain()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var stale = new SemanticToken(new TextRange(0, 5), "function");
		var fresh = new SemanticToken(new TextRange(6, 5), "variable");
		var source = new RecordingSemanticTokensSource(stale) { CurrentVersion = 1 };

		// The first read of the tokens is the moment a store lands: the version moves on and the tokens with it.
		source.OnTokensRead = () =>
		{
			source.OnTokensRead = null;
			source.Current = fresh;
			source.CurrentVersion = 2;
		};

		List<(IReadOnlyList<SemanticToken> Tokens, long Version)> delivered = [];

		using IDisposable subscription = source.Subscribe(documentUri: TestDocumentUris.Of("a.lua"), identity: new DocumentIdentityPolicy(), dispatcher, onChanged: (tokens, version) => delivered.Add((tokens, version)));

		dispatcher.PumpUntilIdle();

		Assert.AreEqual(fresh, delivered.Single().Tokens.Single());
		Assert.AreEqual(2, delivered.Single().Version);
	}

	[TestMethod]
	public void Subscribe_WhenTheCurrentReadThrows_RemovesItsHandlerAndRethrows()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var source = new RecordingSemanticTokensSource(new SemanticToken(new TextRange(0, 5), "function"))
		{
			ReadFailure = new InvalidOperationException("The source failed."),
		};

		Assert.ThrowsExactly<InvalidOperationException>(() => source.Subscribe(documentUri: TestDocumentUris.Of("a.lua"), identity: new DocumentIdentityPolicy(), dispatcher, onChanged: static (_, _) => { }));
		Assert.AreEqual(0, source.HandlerCount);
	}

	private sealed class RecordingSemanticTokensSource(SemanticToken current) : ISemanticTokensSource
	{
		public event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated;

		internal SemanticToken Current { get; set; } = current;

		internal int CurrentVersion { get; set; }

		internal Exception? ReadFailure { get; init; }

		internal Action? OnTokensRead { get; set; }

		internal int HandlerCount => SemanticTokensUpdated?.GetInvocationList().Length ?? 0;

		public IReadOnlyList<SemanticToken> GetSemanticTokens(DocumentUri documentUri)
		{
			if (ReadFailure is { } failure)
				throw failure;

			IReadOnlyList<SemanticToken> tokens = documentUri == TestDocumentUris.Of("a.lua") ? [Current] : [];

			OnTokensRead?.Invoke();

			return tokens;
		}

		public long GetSemanticTokensVersion(DocumentUri documentUri) => CurrentVersion;

		internal void Raise(DocumentUri documentUri, IReadOnlyList<SemanticToken> tokens, long version) =>
			SemanticTokensUpdated?.Invoke(this, new SemanticTokensUpdatedEventArgs(documentUri, tokens, version));
	}
}

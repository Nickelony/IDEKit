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

		List<(IReadOnlyList<SemanticToken> Tokens, long? Version)> delivered = [];

		using IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of("a.lua"),
			identityPolicy: new DocumentIdentityPolicy(),
			dispatcher,
			onChanged: (tokens, version) => delivered.Add((tokens, version))
		);

		source.Raise(TestDocumentUris.Of("b.lua"), [current], version: 9);
		source.Raise(TestDocumentUris.Of("a.lua"), [updated], version: 7);

		dispatcher.PumpUntilIdle();

		Assert.HasCount(2, delivered);
		Assert.AreEqual(current, delivered[0].Tokens.Single());
		Assert.AreEqual(4L, delivered[0].Version);
		Assert.AreEqual(updated, delivered[1].Tokens.Single());
		Assert.AreEqual(7L, delivered[1].Version);
	}

	[TestMethod]
	public void Subscribe_DeliversTheTokensAndTheVersionOfOneRead_WhateverTheSourceStoresAfterIt()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var stale = new SemanticToken(new TextRange(0, 5), "function");
		var fresh = new SemanticToken(new TextRange(6, 5), "variable");
		var source = new RecordingSemanticTokensSource(stale) { CurrentVersion = 1 };

		// A store lands as soon as the read returns: the pair that was read stays a pair, with no second read to disagree with it.
		source.OnTokensRead = () =>
		{
			source.OnTokensRead = null;
			source.Current = fresh;
			source.CurrentVersion = 2;
		};

		List<(IReadOnlyList<SemanticToken> Tokens, long? Version)> delivered = [];

		using IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of("a.lua"),
			identityPolicy: new DocumentIdentityPolicy(),
			dispatcher,
			onChanged: (tokens, version) => delivered.Add((tokens, version))
		);

		dispatcher.PumpUntilIdle();

		Assert.AreEqual(stale, delivered.Single().Tokens.Single());
		Assert.AreEqual(1L, delivered.Single().Version);
		Assert.AreEqual(1, source.ReadCount);
	}

	[TestMethod]
	public void Subscribe_DeliversNullForATextWithoutANumber()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var source = new RecordingSemanticTokensSource(new SemanticToken(new TextRange(0, 5), "function")) { CurrentVersion = null };
		List<long?> versions = [];

		using IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of("a.lua"),
			identityPolicy: new DocumentIdentityPolicy(),
			dispatcher,
			onChanged: (_, version) => versions.Add(version)
		);

		source.Raise(TestDocumentUris.Of("a.lua"), [], version: null);
		dispatcher.PumpUntilIdle();

		Assert.AreSequenceEqual<long?>([null, null], versions);
	}

	[TestMethod]
	public void Subscribe_WhenTheCurrentReadThrows_RemovesItsHandlerAndRethrows()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var source = new RecordingSemanticTokensSource(new SemanticToken(new TextRange(0, 5), "function"))
		{
			ReadFailure = new InvalidOperationException("The source failed."),
		};

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			source.Subscribe(
				documentUri: TestDocumentUris.Of("a.lua"),
				identityPolicy: new DocumentIdentityPolicy(),
				dispatcher,
				onChanged: static (_, _) => { }
			)
		);

		Assert.AreEqual(0, source.HandlerCount);
	}

	private sealed class RecordingSemanticTokensSource(SemanticToken current) : ISemanticTokensSource
	{
		public event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged;

		internal SemanticToken Current { get; set; } = current;

		internal long? CurrentVersion { get; set; }

		internal int ReadCount { get; private set; }

		internal Exception? ReadFailure { get; init; }

		internal Action? OnTokensRead { get; set; }

		internal int HandlerCount => SemanticTokensChanged?.GetInvocationList().Length ?? 0;

		public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri)
		{
			if (ReadFailure is { } failure)
				throw failure;

			ReadCount++;

			SemanticTokensSnapshot set =
				documentUri == TestDocumentUris.Of("a.lua") ? new SemanticTokensSnapshot([Current], CurrentVersion) : SemanticTokensSnapshot.Empty;

			OnTokensRead?.Invoke();

			return set;
		}

		internal void Raise(DocumentUri documentUri, IReadOnlyList<SemanticToken> tokens, long? version) =>
			SemanticTokensChanged?.Invoke(this, new SemanticTokensChangedEventArgs(documentUri, tokens, version));
	}
}

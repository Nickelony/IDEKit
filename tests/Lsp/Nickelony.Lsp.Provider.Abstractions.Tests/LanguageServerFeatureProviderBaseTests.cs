using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Provider.Abstractions.Tests;

/// <summary>Covers the fallbacks of the base class that a fake or a decorator of the provider contract derives from.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderBaseTests
{
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "base-fallbacks", "a.txt"));

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task Members_AnswerTheFallbacksOfAProviderWithoutAServer()
	{
		using var provider = new Fake();

		Assert.IsFalse(provider.IsAvailable);
		Assert.IsFalse(provider.IsLoading);
		Assert.AreEqual(LanguageServerFeatureProviderCapabilities.None, provider.Capabilities);

		Assert.IsEmpty(await provider.GetCompletionItemsAsync(new CompletionRequest(s_document, "x", 1), TestContext.CancellationToken));
		Assert.IsNull(await provider.GetHoverAsync(new HoverRequest(s_document, "x", 0), TestContext.CancellationToken));
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unavailable, await provider.AddWorkspaceFolderAsync(Path.GetTempPath(), TestContext.CancellationToken));
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unavailable, await provider.RemoveWorkspaceFolderAsync(Path.GetTempPath(), TestContext.CancellationToken));
		Assert.IsNull(await provider.WillSaveDocumentAsync(s_document, "x", default, TestContext.CancellationToken));
		Assert.IsEmpty(provider.GetWorkspaceDiagnostics());

		await provider.WaitUntilLoadedAsync(TestContext.CancellationToken);

		// The document calls are ignored.
		provider.OpenDocument(s_document, "x");
		provider.UpdateDocument(s_document, "y", 2);
		provider.CloseDocument(s_document);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_AnswersTheUnsupportedResult()
	{
		using var provider = new Fake();

		RenamePreparationResult result = await provider.PrepareRenameAsync(
			new RenamePreparationRequest(s_document, "x", 0),
			TestContext.CancellationToken
		);

		Assert.AreEqual(RenamePreparationResult.Unsupported(), result);
	}

	[TestMethod]
	public void Events_NeverFireUntilASubclassRaisesThem()
	{
		using var provider = new Fake();

		int capabilitiesChanged = 0;
		var refreshes = new List<FeatureRefreshKind>();

		provider.CapabilitiesChanged += (_, _) => capabilitiesChanged++;
		provider.FeatureRefreshRequested += (_, eventArgs) => refreshes.Add(eventArgs.Kind);

		Assert.AreEqual(0, capabilitiesChanged);
		Assert.IsEmpty(refreshes);

		provider.Raise();

		Assert.AreEqual(1, capabilitiesChanged);
		Assert.AreSequenceEqual([FeatureRefreshKind.InlayHints], refreshes);
	}

	[TestMethod]
	public async Task ASubclass_OverridesOnlyTheFeatureItServes()
	{
		using var provider = new Serving();

		Assert.AreEqual("served", (await provider.GetHoverAsync(new HoverRequest(s_document, "x", 0), TestContext.CancellationToken))?.Content.Value);
		Assert.IsEmpty(await provider.GetCompletionItemsAsync(new CompletionRequest(s_document, "x", 1), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task Dispose_DoesNothingAndMayRunTwice()
	{
		var provider = new Fake();

		provider.Dispose();
		provider.Dispose();

		await provider.DisposeAsync();
	}

	[TestMethod]
	public async Task DisposeAsync_ReachesASubclassThatOverridesOnlyDispose()
	{
		var provider = new DisposingFake();

		await provider.DisposeAsync();

		Assert.AreEqual(1, provider.DisposeCount);
	}

	[TestMethod]
	public void Raise_WithoutEventData_Throws()
	{
		using var provider = new Fake();

		Assert.ThrowsExactly<ArgumentNullException>(() => provider.RaiseDiagnosticsWithoutData());
	}

	private sealed class DisposingFake : LanguageServerFeatureProviderBase
	{
		internal int DisposeCount { get; private set; }

		public override void Dispose()
		{
			DisposeCount++;
			base.Dispose();
		}
	}

	private sealed class Fake : LanguageServerFeatureProviderBase
	{
		internal void RaiseDiagnosticsWithoutData() => RaiseDiagnosticsChanged(null!);

		internal void Raise()
		{
			RaiseCapabilitiesChanged();
			RaiseFeatureRefreshRequested(new FeatureRefreshRequestedEventArgs(FeatureRefreshKind.InlayHints));
		}
	}

	private sealed class Serving : LanguageServerFeatureProviderBase
	{
		public override Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<HoverInformation?>(new HoverInformation("served"));
	}
}

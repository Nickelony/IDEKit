using System.Text.Json;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the retry of a request after a connection boundary when a rename moves its document to a new path
/// while the request is in flight.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRenameRetryTests
{
	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task GetHoverAsync_ARenameWhileTheRequestIsHeld_RetriesUnderTheUriOfTheNewPath()
	{
		string oldPath = TestPaths.Script("old.test");
		string newPath = TestPaths.Script("new.test");

		const string content = "local value = 1";

		var sentUris = new List<string>();
		var firstHoverHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirstHover = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,

			SendRequestHandler = async (method, parameters, _) =>
			{
				if (method != LspMethodNames.Hover)
					return null;

				sentUris.Add(((TextDocumentPositionParams)parameters).TextDocument.Uri);

				if (sentUris.Count == 1)
				{
					firstHoverHeld.SetResult();
					await releaseFirstHover.Task.ConfigureAwait(false);

					// The connection is cut under the request that waits at the server.
					throw new LanguageServerConnectionSupersededException();
				}

				return null;
			},
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		Task hover = provider.GetHoverAsync(
			filePath: oldPath,
			documentText: content,
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);

		await firstHoverHeld.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		provider.RenameDocument(TestDocumentUris.Of(oldPath), TestDocumentUris.Of(newPath), content);

		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);
		releaseFirstHover.SetResult();
		await hover.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(2, sentUris);
		Assert.AreEqual(TestDocumentUris.Of(oldPath).ToString(), sentUris[0]);
		Assert.AreEqual(TestDocumentUris.Of(newPath).ToString(), sentUris[1]);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task GetHoverAsync_ARenameDuringTheRestartTheRetryWaitsFor_ReopensTheDocumentAndRetriesUnderTheNewUri()
	{
		string oldPath = TestPaths.Script("old.test");
		string newPath = TestPaths.Script("new.test");

		const string content = "local value = 1";

		DocumentUri oldUri = TestDocumentUris.Of(oldPath);
		DocumentUri newUri = TestDocumentUris.Of(newPath);

		// The first hover fails at a connection boundary and detaches the connection, so the retry waits for a restart that replays the document.
		using var client = new FakeStatefulLanguageServerClient
		{
			HoverResponse = JsonSerializer.SerializeToElement<object?>(null),
			ConnectionChangedRequestFailuresRemaining = 1,
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		// The rename lands while the restart starts, after the replay took its snapshots of the document under the old URI.
		int starts = 0;

		client.BeforeReturningStartResult = () =>
		{
			if (++starts == 2)
				provider.RenameDocument(oldUri, newUri, content);
		};

		await provider.GetHoverAsync(
			filePath: oldPath,
			documentText: content,
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);

		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(2, starts, "The connection boundary restarted the server once.");

		string[] opened =
		[
			.. client
				.GetNotificationParameters("textDocument/didOpen")
				.Select(static parameters => parameters.GetProperty("textDocument").GetProperty("uri").GetString()!),
		];

		Assert.AreEqual(newUri.ToString(), opened[^1], "The restart reopened the document under the new URI.");

		Assert.AreEqual(
			newUri.ToString(),
			client.GetLastRequestParameters("textDocument/hover").GetProperty("textDocument").GetProperty("uri").GetString()
		);
	}

	public required TestContext TestContext { get; set; }
}

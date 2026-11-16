using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the aggregate classifies the end of a <c>textDocument/prepareRename</c> request, through the real
/// request pipeline.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderPrepareRenameTests
{
	private const string Content = "local a = 1";

	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-provider-prepare-" + Guid.NewGuid().ToString("N"));
	private static readonly string s_filePath = Path.Combine(s_workspaceRoot, "Scripts", "test.test");

	private static FakeLanguageServerClient CreateClient(Func<string, object, CancellationToken, Task<object?>>? handler)
	{
		return new FakeLanguageServerClient
		{
			IsReady = false,
			SupportsRename = true,
			SupportsPrepareRename = true,
			SendRequestHandler = handler,
		};
	}

	private static async Task<RenamePreparationResult> PrepareAsync(
		FakeLanguageServerClient client,
		CancellationToken cancellationToken,
		DocumentUri? documentUri = null
	)
	{
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		return await provider
			.PrepareRenameAsync(
				new RenamePreparationRequest(documentUri ?? TestDocumentUris.Of(s_filePath), Content, symbolOffset: 6),
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task AServerRange_IsRenameableAndCarriesThePlaceholder()
	{
		var response = new PrepareRenameResponse
		{
			Range = new RangePayload(new PositionPayload(0, 6), new PositionPayload(0, 7)),
			Placeholder = "variable a",
		};

		using FakeLanguageServerClient client = CreateClient((_, _, _) => Task.FromResult<object?>(response));

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken);

		Assert.AreEqual(RenamePreparationOutcome.Renameable, result.Outcome);
		Assert.AreEqual("variable a", result.Preparation?.Placeholder);
		Assert.IsNull(result.Message);
	}

	[TestMethod]
	public async Task ANullAnswer_IsNotRenameable_NotAFailure()
	{
		using FakeLanguageServerClient client = CreateClient((_, _, _) => Task.FromResult<object?>(null));

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken);

		Assert.AreEqual(RenamePreparationResult.NotRenameable(), result);
	}

	[TestMethod]
	public async Task ARejection_IsNotRenameableAndCarriesTheMessageOfTheServer()
	{
		using FakeLanguageServerClient client = CreateClient(
			(_, _, _) =>
				throw new LanguageServerRequestRejectedException(errorCode: -32803, message: "You cannot rename this element", innerException: null)
		);

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken);

		Assert.AreEqual(RenamePreparationResult.NotRenameable("You cannot rename this element"), result);
	}

	[TestMethod]
	public async Task ARejectionOfAMissingMethod_IsUnsupported()
	{
		using FakeLanguageServerClient client = CreateClient(
			(_, _, _) => throw new LanguageServerRequestRejectedException(errorCode: -32601, message: "Unhandled method", innerException: null)
		);

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken);

		Assert.AreEqual(RenamePreparationResult.Unsupported(), result);
	}

	[TestMethod]
	[DataRow(-32801)]
	[DataRow(-32800)]
	public async Task ARequestTheServerDropped_IsFailed(int errorCode)
	{
		using FakeLanguageServerClient client = CreateClient(
			(_, _, _) => throw new LanguageServerRequestRejectedException(errorCode, message: "Content modified", innerException: null)
		);

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken);

		Assert.AreEqual(RenamePreparationResult.Failed(), result);
	}

	[TestMethod]
	public async Task ARequestNobodyAnswered_IsFailed()
	{
		using FakeLanguageServerClient client = CreateClient((_, _, _) => throw new OperationCanceledException());

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken);

		Assert.AreEqual(RenamePreparationResult.Failed(), result);
	}

	[TestMethod]
	public async Task ACanceledToken_IsCanceled_AndSendsNothing()
	{
		using FakeLanguageServerClient client = CreateClient((_, _, _) => Task.FromResult<object?>(null));
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		RenamePreparationResult result = await PrepareAsync(client, cancellation.Token);

		Assert.AreEqual(RenamePreparationResult.Canceled(), result);
		Assert.DoesNotContain(LspMethodNames.PrepareRename, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task AServerWithoutRename_IsUnsupported()
	{
		using FakeLanguageServerClient client = CreateClient(handler: null);

		client.SupportsRename = false;
		client.SupportsPrepareRename = false;

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken);

		Assert.AreEqual(RenamePreparationResult.Unsupported(), result);
		Assert.DoesNotContain(LspMethodNames.PrepareRename, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task ADocumentOfAnUnservedScheme_IsUnsupported_AndSendsNothing()
	{
		using FakeLanguageServerClient client = CreateClient((_, _, _) => Task.FromResult<object?>(null));

		RenamePreparationResult result = await PrepareAsync(client, TestContext.CancellationToken, TestDocumentUris.NonFile);

		Assert.AreEqual(RenamePreparationResult.Unsupported(), result);
		Assert.DoesNotContain(LspMethodNames.PrepareRename, client.GetSentMethodNames());
	}

	public required TestContext TestContext { get; set; }
}

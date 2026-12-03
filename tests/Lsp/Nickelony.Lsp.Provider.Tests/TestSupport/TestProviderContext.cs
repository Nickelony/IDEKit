using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Builds the provider context a collaborator test needs, without a provider.</summary>
internal static class TestProviderContext
{
	/// <summary>Creates a context over a fresh tracker.</summary>
	/// <param name="client">The language-server client, or <see langword="null"/> for none.</param>
	/// <param name="logger">
	/// The logger the collaborators under test write to, or <see langword="null"/> for a no-op logger.
	/// </param>
	/// <param name="options">The provider tunables, or <see langword="null"/> for the defaults.</param>
	/// <param name="documentSchemes">
	/// The schemes the context serves, or <see langword="null"/> for <c>file</c> alone.
	/// </param>
	/// <returns>A context whose display name is <c>Test</c>.</returns>
	internal static ProviderContext Create(
		ILanguageServerClient? client,
		ILogger? logger = null,
		LanguageServerFeatureProviderOptions? options = null,
		IReadOnlyList<string>? documentSchemes = null
	)
	{
		return CreateWithRunner(client, logger, options, documentSchemes).Context;
	}

	/// <summary>
	/// Creates a context over a fresh tracker, and the request runner that never restarts the connection.
	/// </summary>
	/// <param name="client">The language-server client, or <see langword="null"/> for none.</param>
	/// <param name="logger">
	/// The logger the collaborators under test write to, or <see langword="null"/> for a no-op logger.
	/// </param>
	/// <param name="options">The provider tunables, or <see langword="null"/> for the defaults.</param>
	/// <param name="documentSchemes">
	/// The schemes the context serves, or <see langword="null"/> for <c>file</c> alone.
	/// </param>
	/// <returns>A context whose display name is <c>Test</c>, and a runner over the same client and disposal.</returns>
	internal static (ProviderContext Context, RequestRunner Runner) CreateWithRunner(
		ILanguageServerClient? client,
		ILogger? logger = null,
		LanguageServerFeatureProviderOptions? options = null,
		IReadOnlyList<string>? documentSchemes = null
	)
	{
		LanguageServerFeatureProviderOptions providerOptions = options ?? LanguageServerFeatureProviderOptions.Default;

		var documents = new MirroredDocumentTracker();
		var disposal = new ProviderLifetime();

		var runner = new RequestRunner(
			new RequestRunnerContext(
				WorkspaceRootFolderPathsDisplayText: TestPaths.Root,
				client,
				Options: providerOptions,
				disposal,
				EnsureConnectionStartedAsync: _ => Task.FromResult(true),
				Timeouts: new RequestTimeoutCounter(providerOptions.RequestTimeoutRestartThreshold),
				Logger: NullLogger.Instance
			)
		);

		var context = new ProviderContext(
			client,
			documents,
			disposal,
			providerDisplayName: "Test",
			options: providerOptions,
			logger: logger ?? NullLogger.Instance,
			documentSchemes: documentSchemes
		);

		return (context, runner);
	}
}

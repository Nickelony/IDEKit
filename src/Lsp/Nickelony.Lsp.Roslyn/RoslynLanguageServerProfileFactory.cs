using Nickelony.CodeKit.Text.Identifiers;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Roslyn;

/// <summary>
/// Creates the profile that makes <see cref="LanguageServerFeatureProvider"/> serve C# or Visual Basic
/// through the Roslyn language server.
/// </summary>
/// <remarks>
/// A profile
/// serves one language or several, and a profile of several starts one server process for all of them. The repository's
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md">consumer integration guide</see>
/// describes the construction, disposal, and threading contract.
/// </remarks>
public static class RoslynLanguageServerProfileFactory
{
	// The Roslyn language server also ends a line at U+0085, U+2028 and U+2029, so its line numbers differ from those of an editor
	// that does not. The profile and the reader of the commands that a lens carries count lines this way.
	internal const LineTerminatorMode ServerLineTerminators = LineTerminatorMode.Unicode;

	// The fallback message, and the shared identifier rule extended with '.', so a dotted member access resolves as one selectable run. The
	// Roslyn language server reports precise ranges, so the extension only widens the degenerate-range fallback.
	private static readonly DiagnosticMappingPolicy s_diagnosticMappingPolicy = new()
	{
		UnknownMessage = "Unknown diagnostic.",

		WordCharacters = IdentifierCharacterPolicy.Create(static character =>
			IdentifierCharacterPolicy.Default.IsPartCharacter(character) || character == '.'
		),

		// The server tags an unused using as unnecessary but sends no deprecated tag for a call of an obsolete member, so the codes of the compiler
		// diagnostics for obsolete members stand for it.
		DeprecatedCodes = new HashSet<string>(StringComparer.Ordinal) { "CS0612", "CS0618", "CS0619" },
	};

	// The Roslyn language server reads its options from the configuration push and the workspace/configuration requests, which the profile derives
	// from its own options rather than from a workspace file, so no change to a workspace file can invalidate the settings. A change to a watched
	// build input is still forwarded to the server, which reloads the affected projects itself.
	private static readonly Func<string, bool> s_isConfigurationPath = static _ => false;

	/// <summary>The client capabilities the Roslyn language server needs beyond the shared baseline.</summary>
	/// <remarks>
	/// The advertised set is bounded by what the shared provider framework consumes end to end. The code-action kinds
	/// mirror the quickfix, refactor and source kinds the Roslyn language server serves. The provider maps kinds
	/// as opaque strings and applies the literal action's edits, so the set bounds which actions the server may return
	/// and excludes no kind the provider can apply.
	/// </remarks>
	internal static LanguageServerClientCapabilitiesOptions ClientCapabilities { get; } =
		LanguageServerClientCapabilitiesOptions.Default with
		{
			CodeActionKinds =
			[
				"",
				"quickfix",
				"refactor",
				"refactor.extract",
				"refactor.inline",
				"refactor.rewrite",
				"source",
				"source.organizeImports",
				"source.fixAll",
			],

			SupportsPullDiagnostics = true,
		};

	/// <summary>Creates the profile of a shipped language.</summary>
	/// <param name="language">The language that the profile serves.</param>
	/// <param name="options">The Roslyn session options to apply, or <see langword="null"/> for the defaults.</param>
	/// <returns>
	/// A profile whose watch specifications are the language's own source and project patterns followed
	/// by the shared build inputs. The options apply only to a client that the provider creates itself.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="language"/> is not a defined value.</exception>
	/// <remarks>
	/// The profile keeps the default <see cref="LanguageServerProfile.DocumentSchemes"/>, so the provider
	/// serves <c>file</c> documents only and no <c>untitled</c> or other document reaches the Roslyn language server;
	/// the server is not verified against a document that is not a file.
	/// </remarks>
	public static LanguageServerProfile Create(RoslynLanguage language, RoslynLanguageServerOptions? options = null) =>
		Create(RoslynLanguageDescriptor.For(language), options);

	/// <summary>Creates the profile that serves several languages from one server process.</summary>
	/// <param name="languages">The languages that the profile serves; a language listed twice counts once.</param>
	/// <param name="options">The Roslyn session options to apply, or <see langword="null"/> for the defaults.</param>
	/// <returns>
	/// A profile that opens each document with the language identifier its file extension names, and whose watch
	/// specifications and project files cover every language. The options apply only to a client that the provider
	/// creates itself.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="languages"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="languages"/> is empty.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A language is not a defined value.</exception>
	/// <remarks>
	/// A document with an extension no listed language owns is opened as the first listed language. A server build
	/// that lacks a language, such as the one the C# extension of Visual Studio Code installs for Visual Basic,
	/// answers no feature for a document of that language.
	/// </remarks>
	public static LanguageServerProfile CreateForLanguages(IReadOnlyCollection<RoslynLanguage> languages, RoslynLanguageServerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(languages);

		if (languages.Count == 0)
			throw new ArgumentException("The profile needs at least one language.", nameof(languages));

		return Create([.. languages.Distinct().Select(RoslynLanguageDescriptor.For)], options);
	}

	/// <summary>Creates the profile of a language that a descriptor describes.</summary>
	/// <param name="descriptor">The language to serve.</param>
	/// <param name="options">The Roslyn session options to apply, or <see langword="null"/> for the defaults.</param>
	/// <returns>The profile.</returns>
	internal static LanguageServerProfile Create(RoslynLanguageDescriptor descriptor, RoslynLanguageServerOptions? options = null) =>
		Create([descriptor], options);

	/// <summary>Creates the profile of the languages that the descriptors describe.</summary>
	/// <param name="descriptors">
	/// The languages to serve, with at least one; the first is the profile's default language.
	/// </param>
	/// <param name="options">The Roslyn session options to apply, or <see langword="null"/> for the defaults.</param>
	/// <returns>The profile.</returns>
	internal static LanguageServerProfile Create(IReadOnlyList<RoslynLanguageDescriptor> descriptors, RoslynLanguageServerOptions? options = null)
	{
		RoslynLanguageServerOptions serverOptions = options ?? RoslynLanguageServerOptions.Default;

		return new LanguageServerProfile
		{
			LanguageId = descriptors[0].LanguageId,
			LanguageIdsByExtension = descriptors.ToDictionary(descriptor => descriptor.SourceFileExtension, descriptor => descriptor.LanguageId),
			LanguageDisplayName = string.Join(" and ", descriptors.Select(descriptor => descriptor.DisplayName)),
			ServerDisplayName = "Roslyn language server",

			WatchSpecifications = WorkspaceConventions.ComposeWatchSpecifications([
				.. descriptors.SelectMany(descriptor => descriptor.WatchSpecifications),
			]),

			DiagnosticMappingPolicy = s_diagnosticMappingPolicy,
			ServerLineTerminators = ServerLineTerminators,
			ClientCapabilities = ClientCapabilities,
			Launch = LanguageServerLaunchOptions.Default with { ArgumentList = ServerArgumentsBuilder.Build(serverOptions) },

			Hooks = new LanguageServerProfileHooks
			{
				IsConfigurationPath = s_isConfigurationPath,
				SettingsFactory = () => SettingsBuilder.Build(serverOptions),
				InitializationOptionsFactory = () => InitializationOptionsBuilder.Build(serverOptions),
				ClientCodeActionsFactory = serverOptions.OfferNestedAndFixAllCodeActions ? ClientCodeActionBuilder.Build : null,
				ClientCompletionEditFactory = ClientCompletionEditBuilder.Build,

				SessionStartNotificationsFactory = (roots, cancellationToken) =>
					ProjectLoadNotificationBuilder.Build(descriptors, options: serverOptions, workspaceRootFolderPaths: roots, cancellationToken),
			},
		};
	}
}

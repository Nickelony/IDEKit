using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>The options a provider hands the client it creates from a profile.</summary>
/// <param name="Options">
/// The payload factories of the client, each of which reads its profile member when the client runs it.
/// </param>
/// <param name="Launch">The launch settings of the stdio transport that connects the client.</param>
/// <remarks>
/// The provider keeps the specification of the client it created, so a test reads what the constructor handed
/// the client.
/// </remarks>
internal sealed record ClientSpecification(LanguageServerClientOptions Options, LanguageServerLaunchOptions Launch)
{
	/// <summary>Maps the members of <paramref name="profile"/> that the client consumes.</summary>
	/// <param name="profile">The profile whose hooks, client capabilities and launch settings the client takes.</param>
	/// <param name="providerOptions">
	/// The provider tunables whose document identity, bounds on server output, lifecycle budgets, trace level, locale and
	/// host information the client takes, or <see langword="null"/> for the defaults.
	/// </param>
	/// <returns>The specification of the client.</returns>
	internal static ClientSpecification From(LanguageServerProfile profile, LanguageServerFeatureProviderOptions? providerOptions)
	{
		LanguageServerFeatureProviderOptions tunables = providerOptions ?? LanguageServerFeatureProviderOptions.Default;

		var options = new LanguageServerClientOptions
		{
			SettingsFactory = profile.Hooks.SettingsFactory,
			ResourceSettingsFactory = profile.Hooks.ResourceSettingsFactory,
			ClientCapabilitiesFactory = _ => BuildCapabilities(profile, tunables),
			InitializationOptionsFactory = _ => profile.Hooks.InitializationOptionsFactory(),
			InitializeRequestTimeout = tunables.InitializeRequestTimeout,
			ShutdownRequestTimeout = tunables.ShutdownRequestTimeout,
			DisposeWaitTimeout = tunables.DisposeWaitTimeout,
			IdentityPolicy = tunables.IdentityPolicy,
			ServerOutput = tunables.ServerOutput,
			HangReport = tunables.HangReport,
			Trace = ServerTraceModeConversion.ToProtocol(tunables.Trace),
			Locale = tunables.Locale,

			ClientInfo = tunables.ClientInfo is { } application
				? new ClientInfoPayload { Name = application.Name, Version = application.Version }
				: null,

			ResponsivenessProbe = profile.ResponsivenessProbe,
			HonorDynamicRegistration = tunables.HonorDynamicRegistration,
			GetWorkspaceFolderName = tunables.GetWorkspaceFolderName,
		};

		if (profile.Hooks.SessionStartNotificationsFactory is { } buildSessionStartNotifications)
			options = options with { SessionStartNotificationsFactory = buildSessionStartNotifications };

		return new ClientSpecification(options, profile.Launch);
	}

	/// <summary>Builds the client capabilities of a profile.</summary>
	/// <remarks>
	/// A profile without watch specifications watches no file and sends no file change, so the payload leaves
	/// out <c>workspace.didChangeWatchedFiles</c> and a server never registers watchers that nothing would serve.
	/// </remarks>
	private static JsonObject BuildCapabilities(LanguageServerProfile profile, LanguageServerFeatureProviderOptions tunables)
	{
		JsonObject capabilities = LanguageServerClientCapabilitiesBuilder.Build(profile.ClientCapabilities, tunables);

		if (profile.WatchSpecifications.Count == 0 && capabilities["workspace"] is JsonObject workspace)
			_ = workspace.Remove("didChangeWatchedFiles");

		return capabilities;
	}
}

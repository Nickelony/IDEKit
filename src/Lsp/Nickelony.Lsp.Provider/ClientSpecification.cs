namespace Nickelony.Lsp.Provider;

/// <summary>The options a provider hands the client it creates from a profile.</summary>
/// <param name="Options">The payload factories of the client, each of which reads its profile member when the client runs it.</param>
/// <param name="Launch">The launch settings of the stdio transport that connects the client.</param>
/// <remarks>
/// The provider keeps the specification of the client it created, so a test reads what the constructor handed the client.
/// </remarks>
internal sealed record ClientSpecification(LanguageServerClientOptions Options, StdioLanguageServerTransportOptions Launch)
{
	/// <summary>Maps the members of <paramref name="profile"/> that the client consumes.</summary>
	/// <param name="profile">The profile whose hooks, client capabilities and launch settings the client takes.</param>
	/// <param name="providerOptions">
	/// The provider tunables whose document identity, bounds on server output and trace level the client takes,
	/// or <see langword="null"/> for the defaults.
	/// </param>
	/// <returns>The specification of the client.</returns>
	internal static ClientSpecification From(LanguageServerProfile profile, LanguageServerFeatureProviderOptions? providerOptions)
	{
		LanguageServerFeatureProviderOptions tunables = providerOptions ?? LanguageServerFeatureProviderOptions.Default;

		var options = new LanguageServerClientOptions
		{
			SettingsFactory = profile.Hooks.SettingsFactory,
			ClientCapabilitiesFactory = _ => LanguageServerClientCapabilitiesBuilder.Build(profile.ClientCapabilities),
			InitializationOptionsFactory = _ => profile.Hooks.InitializationOptionsFactory(),
			DocumentIdentity = tunables.DocumentIdentity,
			ServerOutput = tunables.ServerOutput,
			Trace = ServerTraceModeConversion.ToProtocol(tunables.Trace),
			ResponsivenessProbe = profile.Hooks.ResponsivenessProbe,
		};

		if (profile.Hooks.SessionStartNotificationsFactory is { } buildSessionStartNotifications)
			options = options with { SessionStartNotificationsFactory = buildSessionStartNotifications };

		return new ClientSpecification(options, profile.Launch);
	}
}

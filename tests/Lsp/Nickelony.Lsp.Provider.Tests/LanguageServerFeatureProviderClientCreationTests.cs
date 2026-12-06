using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the client that the public constructor creates from a profile and a server executable path.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderClientCreationTests
{
	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	public async Task Constructor_WithABlankExecutablePath_LeavesTheLanguageServerUnavailable(string? serverExecutablePath)
	{
		using var provider = new LanguageServerFeatureProvider(TestProviders.Profile, [TestPaths.Root], serverExecutablePath);
		var failures = new List<StartupFailedEventArgs>();

		provider.StartupFailed += (_, eventArgs) => failures.Add(eventArgs);

		Assert.IsNull(
			await provider
				.GetHoverAsync(
					filePath: Path.Combine(TestPaths.Root, "a.test"),
					documentText: "local a = 1",
					position: new TextPosition(0, 0),
					cancellationToken: TestContext.CancellationToken
				)
				.ConfigureAwait(false)
		);

		Assert.IsFalse(provider.IsAvailable);
		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.AreEqual(TestProviders.ClientUnavailableFailureMessage, Assert.ContainsSingle(failures).Failure.Message);
	}

	[TestMethod]
	public void Constructor_WithAnExecutablePath_CreatesAnUnstartedClient()
	{
		using var provider = new LanguageServerFeatureProvider(TestProviders.Profile, [TestPaths.Root], Path.Combine(TestPaths.Root, "server.exe"));

		Assert.IsFalse(provider.IsAvailable);
		Assert.AreEqual(LanguageServerFeatureProviderState.Unavailable, provider.State);
	}

	[TestMethod]
	public async Task Constructor_HandsTheEditHookOfTheClientAProbeOfTheDocumentsTheProviderTracks()
	{
		var received = new List<WorkspaceEdit>();

		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile with
			{
				DocumentSchemes = ["file", "untitled"],
			},

			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),

			hooks: new LanguageServerFeatureProviderHooks
			{
				ApplyWorkspaceEditAsync = (edit, _) =>
				{
					received.Add(edit);
					return Task.FromResult(true);
				},
			}
		);

		Assert.IsNotNull(provider.ClientHooks?.ApplyWorkspaceEditAsync);

		var parameters = new ApplyWorkspaceEditParams(
			Label: null,

			new WorkspaceEditPayload(
				changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
				{
					["untitled:Untitled-1"] = [new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), "x")],
				},

				documentChanges: null
			)
		);

		ApplyWorkspaceEditResponse untracked = await provider.ClientHooks.ApplyWorkspaceEditAsync(parameters, TestContext.CancellationToken);

		Assert.IsFalse(untracked.Applied);
		Assert.IsEmpty(received);

		provider.Composition.Documents.Synchronize(
			documentUri: TestDocumentUris.NonFile,
			content: "text",
			leases: DocumentLeaseKinds.Open,
			includeChangeRange: false,
			requestLease: null
		);

		ApplyWorkspaceEditResponse tracked = await provider.ClientHooks.ApplyWorkspaceEditAsync(parameters, TestContext.CancellationToken);

		Assert.IsTrue(tracked.Applied);
		Assert.AreEqual("untitled:Untitled-1", Assert.ContainsSingle(received).DocumentEdits[0].DocumentUri.ToString());
	}

	[TestMethod]
	public void Constructor_RunsNoProfileDelegate()
	{
		int delegateRuns = 0;

		LanguageServerProfile profile = TestProviders.CreateProfile() with
		{
			Hooks = new LanguageServerProfileHooks
			{
				IsConfigurationPath = _ =>
				{
					delegateRuns++;
					return false;
				},

				SettingsFactory = () =>
				{
					delegateRuns++;
					return new System.Text.Json.Nodes.JsonObject();
				},

				InitializationOptionsFactory = () =>
				{
					delegateRuns++;
					return null;
				},

				SessionStartNotificationsFactory = (_, _) =>
				{
					delegateRuns++;
					return [];
				},
			},
		};

		using var provider = new LanguageServerFeatureProvider(profile, [TestPaths.Root], Path.Combine(TestPaths.Root, "server.exe"));

		Assert.AreEqual(0, delegateRuns);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("  ")]
	public void Constructor_WithABlankExecutablePath_CreatesNoClientSpecification(string? serverExecutablePath)
	{
		using var provider = new LanguageServerFeatureProvider(TestProviders.Profile, [TestPaths.Root], serverExecutablePath);
		Assert.IsNull(provider.ClientSpecification);
	}

	[TestMethod]
	public void Constructor_WithANonDefaultLaunch_HandsTheLaunchSettingsToTheClientTransport()
	{
		var launch = new LanguageServerLaunchOptions
		{
			ArgumentList = ["--stdio", "--probe"],
			EnvironmentVariables = new Dictionary<string, string> { ["PROBE_VARIABLE"] = "probe" },
		};

		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.CreateProfile() with { Launch = launch });

		LanguageServerLaunchOptions handedOver = RequireSpecification(provider).Launch;

		Assert.AreSame(launch, handedOver);
		Assert.AreSequenceEqual(["--stdio", "--probe"], [.. handedOver.ArgumentList]);
		Assert.AreEqual("probe", handedOver.EnvironmentVariables["PROBE_VARIABLE"]);
	}

	[TestMethod]
	public void Constructor_HandsTheServerOutputBoundsOfTheProviderOptionsToTheClient()
	{
		LanguageServerOutputOptions bounds = LanguageServerOutputOptions.Default with { MaxFrameBytes = null, MaxLoggedTextCharacters = 123 };

		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),

			options: LanguageServerFeatureProviderOptions.Default with
			{
				ServerOutput = bounds,
			}
		);

		Assert.AreSame(bounds, RequireSpecification(provider).Options.ServerOutput);
	}

	[TestMethod]
	public void Constructor_HandsTheHangReportOfTheProviderOptionsToTheClient()
	{
		HangReportOptions hangReport = HangReportOptions.Default with { RequestWaitThreshold = TimeSpan.FromSeconds(7) };

		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),

			options: LanguageServerFeatureProviderOptions.Default with
			{
				HangReport = hangReport,
			}
		);

		Assert.AreSame(hangReport, RequireSpecification(provider).Options.HangReport);
	}

	[TestMethod]
	public void Constructor_WithoutProviderOptions_HandsTheDefaultServerOutputBoundsToTheClient()
	{
		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.Profile);
		Assert.AreSame(LanguageServerOutputOptions.Default, RequireSpecification(provider).Options.ServerOutput);
	}

	[TestMethod]
	public void Constructor_HandsTheIdentityPolicyOfTheProviderOptionsToTheClient()
	{
		var identityPolicy = new DocumentIdentityPolicy
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive,

			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy>
			{
				[Path.Combine(TestPaths.Root, "Insensitive")] = LocalPathComparisonPolicy.CaseInsensitive,
			},
		};

		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),

			options: LanguageServerFeatureProviderOptions.Default with
			{
				IdentityPolicy = identityPolicy,
			}
		);

		Assert.AreSame(identityPolicy, RequireSpecification(provider).Options.IdentityPolicy);
	}

	[TestMethod]
	public void Constructor_WithoutProviderOptions_HandsThePlatformIdentityPolicyToTheClient()
	{
		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.Profile);
		Assert.AreSame(LanguageServerFeatureProviderOptions.Default.IdentityPolicy, RequireSpecification(provider).Options.IdentityPolicy);
	}

	[TestMethod]
	public void Constructor_WithACaseSensitiveComparison_AcceptsWorkspaceRootsThatDifferOnlyByCase()
	{
		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [Path.Combine(TestPaths.Root, "Docs"), Path.Combine(TestPaths.Root, "docs")],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),

			options: LanguageServerFeatureProviderOptions.Default with
			{
				IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
			}
		);

		Assert.IsNotNull(provider.ClientSpecification);
	}

	[TestMethod]
	public void Constructor_WithNonDefaultClientCapabilities_HandsTheCapabilitiesPayloadToTheClient()
	{
		var capabilities = new LanguageServerClientCapabilitiesOptions { SupportsPullDiagnostics = true };

		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.CreateProfile() with { ClientCapabilities = capabilities });

		var payload = RequireSpecification(provider).Options.ClientCapabilitiesFactory([TestPaths.Root]) as JsonNode;

		Assert.IsTrue(JsonNode.DeepEquals(LanguageServerClientCapabilitiesBuilder.Build(capabilities), payload));
		Assert.IsFalse(JsonNode.DeepEquals(LanguageServerClientCapabilitiesBuilder.Build(LanguageServerClientCapabilitiesOptions.Default), payload));
	}

	[TestMethod]
	public void Constructor_WithAProfileThatWatchesNoFiles_LeavesOutTheWatchedFilesCapability()
	{
		using LanguageServerFeatureProvider watching = CreateProvider(TestProviders.Profile);
		using LanguageServerFeatureProvider silent = CreateProvider(TestProviders.CreateProfile() with { WatchSpecifications = [] });

		var advertised = RequireSpecification(watching).Options.ClientCapabilitiesFactory([TestPaths.Root]) as JsonNode;
		var unadvertised = RequireSpecification(silent).Options.ClientCapabilitiesFactory([TestPaths.Root]) as JsonNode;

		// A profile that watches nothing sends no file change, so a server that registers watchers would wait for events that never come.
		Assert.IsNotNull(advertised?["workspace"]?["didChangeWatchedFiles"]);
		Assert.IsNull(unadvertised?["workspace"]?["didChangeWatchedFiles"]);
		Assert.IsNotNull(unadvertised?["workspace"]?["fileOperations"]);
	}

	[TestMethod]
	public void Constructor_WithAHostThatAppliesResourceOperations_AdvertisesTheWorkspaceEditToTheServer()
	{
		using var applying = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),
			options: new LanguageServerFeatureProviderOptions { ApplyResourceOperations = true }
		);

		using LanguageServerFeatureProvider plain = CreateProvider(TestProviders.Profile);

		var advertised = RequireSpecification(applying).Options.ClientCapabilitiesFactory([TestPaths.Root]) as JsonNode;
		var unadvertised = RequireSpecification(plain).Options.ClientCapabilitiesFactory([TestPaths.Root]) as JsonNode;

		Assert.IsNotNull(advertised?["workspace"]?["workspaceEdit"]?["resourceOperations"]);
		Assert.IsNull(unadvertised?["workspace"]?["workspaceEdit"]);
	}

	[TestMethod]
	public void Constructor_WithAHostThatConfirmsAnnotatedEdits_AdvertisesChangeAnnotationsToTheServer()
	{
		using var confirming = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),
			options: new LanguageServerFeatureProviderOptions { ConfirmAnnotatedEdits = true }
		);

		using LanguageServerFeatureProvider plain = CreateProvider(TestProviders.Profile);

		var advertised = RequireSpecification(confirming).Options.ClientCapabilitiesFactory([TestPaths.Root]) as JsonNode;
		var unadvertised = RequireSpecification(plain).Options.ClientCapabilitiesFactory([TestPaths.Root]) as JsonNode;

		Assert.AreEqual(true, advertised?["workspace"]?["workspaceEdit"]?["changeAnnotationSupport"]?["groupsOnLabel"]?.GetValue<bool>());
		Assert.IsNull(unadvertised?["workspace"]?["workspaceEdit"]);
	}

	[TestMethod]
	public void Constructor_WithAWorkspaceFolderName_HandsItToTheClient()
	{
		Func<string, string> name = static path => path;

		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),
			options: new LanguageServerFeatureProviderOptions { GetWorkspaceFolderName = name }
		);

		Assert.AreSame(name, RequireSpecification(provider).Options.GetWorkspaceFolderName);
	}

	[TestMethod]
	public void Constructor_WithASettingsHook_HandsTheSettingsToTheClient()
	{
		var settings = new JsonObject { ["probe"] = true };

		using LanguageServerFeatureProvider provider = CreateProvider(CreateProfileWithHooks(buildSettings: () => settings));

		Assert.AreSame(settings, RequireSpecification(provider).Options.SettingsFactory());
	}

	[TestMethod]
	public void Constructor_WithAnInitializationOptionsHook_HandsTheOptionsToTheClient()
	{
		object initializationOptions = new();

		using LanguageServerFeatureProvider provider = CreateProvider(
			CreateProfileWithHooks(buildInitializationOptions: () => initializationOptions)
		);

		Assert.AreSame(initializationOptions, RequireSpecification(provider).Options.InitializationOptionsFactory([TestPaths.Root]));
	}

	[TestMethod]
	public void Constructor_WithASessionStartNotificationsHook_HandsTheNotificationsToTheClient()
	{
		IReadOnlyList<string>? receivedRoots = null;
		CancellationToken receivedToken = default;
		IReadOnlyList<SessionStartNotification> notifications = [new("probe/open", null)];

		using LanguageServerFeatureProvider provider = CreateProvider(
			CreateProfileWithHooks(
				buildSessionStartNotifications: (roots, cancellationToken) =>
				{
					receivedRoots = roots;
					receivedToken = cancellationToken;

					return notifications;
				}
			)
		);

		IReadOnlyList<string> clientRoots = [TestPaths.Root];
		using var cancellation = new CancellationTokenSource();

		Assert.AreSame(notifications, RequireSpecification(provider).Options.SessionStartNotificationsFactory(clientRoots, cancellation.Token));
		Assert.AreSame(clientRoots, receivedRoots);
		Assert.AreEqual(cancellation.Token, receivedToken);
	}

	[TestMethod]
	public void Constructor_WithoutASessionStartNotificationsHook_SendsNoNotifications()
	{
		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.CreateProfile());
		Assert.IsEmpty(RequireSpecification(provider).Options.SessionStartNotificationsFactory([TestPaths.Root], CancellationToken.None));
	}

	[TestMethod]
	public void Constructor_WithALocaleAndClientInfo_HandsThemToTheClient()
	{
		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),
			options: new LanguageServerFeatureProviderOptions { Locale = "de-DE", ClientInfo = new ClientInfo("Tomb Editor", "2.0") }
		);

		LanguageServerClientOptions options = RequireSpecification(provider).Options;

		Assert.AreEqual("de-DE", options.Locale);
		Assert.AreEqual(new ClientInfoPayload { Name = "Tomb Editor", Version = "2.0" }, options.ClientInfo);
	}

	[TestMethod]
	public void Constructor_WithoutALocaleOrClientInfo_SendsNeither()
	{
		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.CreateProfile());
		LanguageServerClientOptions options = RequireSpecification(provider).Options;

		Assert.IsNull(options.Locale);
		Assert.IsNull(options.ClientInfo);
	}

	[TestMethod]
	public void Constructor_WithAResponsivenessProbe_HandsTheProbeToTheClient()
	{
		var probe = new ResponsivenessProbe { Method = "probe/ping" };

		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.CreateProfile() with { ResponsivenessProbe = probe });

		Assert.AreSame(probe, RequireSpecification(provider).Options.ResponsivenessProbe);
	}

	[TestMethod]
	public void Constructor_WithAProfileThatKeepsTheDefaultProbe_HandsTheUnknownRequestProbeToTheClient()
	{
		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.CreateProfile());
		Assert.AreSame(ResponsivenessProbe.UnknownRequest, RequireSpecification(provider).Options.ResponsivenessProbe);
	}

	[TestMethod]
	public void Constructor_WithANullResponsivenessProbe_LeavesTheClientProbeUnset()
	{
		using LanguageServerFeatureProvider provider = CreateProvider(TestProviders.CreateProfile() with { ResponsivenessProbe = null });
		Assert.IsNull(RequireSpecification(provider).Options.ResponsivenessProbe);
	}

	[TestMethod]
	public void Constructor_WithAnInvalidRootList_NamesTheParameter()
	{
		ArgumentException relative = Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerFeatureProvider(TestProviders.Profile, ["relative/root"], "server.exe")
		);

		ArgumentNullException missing = Assert.ThrowsExactly<ArgumentNullException>(() =>
			new LanguageServerFeatureProvider(TestProviders.Profile, null!, "server.exe")
		);

		Assert.AreEqual("workspaceRootFolderPaths", relative.ParamName);
		Assert.AreEqual("workspaceRootFolderPaths", missing.ParamName);
	}

	[TestMethod]
	public void Constructor_WithANullProfile_NamesTheParameter()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			new LanguageServerFeatureProvider(null!, [TestPaths.Root], "server.exe")
		);

		Assert.AreEqual("profile", exception.ParamName);
	}

	[TestMethod]
	public void Constructor_WithAnEmptyRootList_ModelsAFolderlessSession()
	{
		using var provider = new LanguageServerFeatureProvider(TestProviders.Profile, [], Path.Combine(TestPaths.Root, "server.exe"));
		Assert.AreEqual(LanguageServerFeatureProviderState.Unavailable, provider.State);
	}

	[TestMethod]
	public void Constructor_WithADuplicateRoot_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerFeatureProvider(TestProviders.Profile, [TestPaths.Root, TestPaths.Root], Path.Combine(TestPaths.Root, "server.exe"))
		);
	}

	[TestMethod]
	public void Constructor_WithCaseVariantRootsUnderACaseInsensitiveComparison_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerFeatureProvider(
				profile: TestProviders.Profile,
				workspaceRootFolderPaths: [Path.Combine(TestPaths.Root, "Case"), Path.Combine(TestPaths.Root, "CASE")],
				serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),
				options: TestOptions.CaseInsensitive
			)
		);
	}

	[TestMethod]
	public async Task Constructor_ForwardsTheLoggerToTheClient()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		string executablePath = Path.Combine(TestPaths.Root, "missing-server.exe");

		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: executablePath,
			logger: logger
		);

		// A missing executable fails the start, which the client reports through the logger it was given.
		await provider
			.GetHoverAsync(
				filePath: Path.Combine(TestPaths.Root, "a.test"),
				documentText: "local a = 1",
				position: new TextPosition(0, 0),
				cancellationToken: TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.Contains(message => message.Contains("missing-server.exe", StringComparison.Ordinal), logger.Messages);
	}

	private static LanguageServerFeatureProvider CreateProvider(LanguageServerProfile profile) =>
		new(profile, [TestPaths.Root], Path.Combine(TestPaths.Root, "server.exe"));

	private static ClientSpecification RequireSpecification(LanguageServerFeatureProvider provider)
	{
		Assert.IsNotNull(provider.ClientSpecification);
		return provider.ClientSpecification;
	}

	/// <summary>
	/// Creates the test profile with the given hooks and the defaults of the test language for the rest.
	/// </summary>
	private static LanguageServerProfile CreateProfileWithHooks(
		Func<JsonNode>? buildSettings = null,
		Func<object?>? buildInitializationOptions = null,
		Func<IReadOnlyList<string>, CancellationToken, IReadOnlyList<SessionStartNotification>>? buildSessionStartNotifications = null
	)
	{
		LanguageServerProfileHooks defaults = TestProviders.Profile.Hooks;

		return TestProviders.CreateProfile() with
		{
			Hooks = new LanguageServerProfileHooks
			{
				IsConfigurationPath = defaults.IsConfigurationPath,
				SettingsFactory = buildSettings ?? defaults.SettingsFactory,
				InitializationOptionsFactory = buildInitializationOptions ?? defaults.InitializationOptionsFactory,
				SessionStartNotificationsFactory = buildSessionStartNotifications,
			},
		};
	}

	public required TestContext TestContext { get; set; }
}

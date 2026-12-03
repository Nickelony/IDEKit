using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Derives the negotiated server capabilities from the capabilities of the initialize response
/// and the dynamic registrations.
/// </summary>
/// <remarks>
/// A registration of a method in <see cref="HonoredDynamicCapability.All"/>
/// overlays the capability it names, so the provider reads one flag whether the server
/// stated it statically or registered it. The registrations of one method combine, because a server may register
/// a method once for each language: their lists unite and their flags OR, and the later registration decides the rest.
/// A capability that the server also stated statically counts as the first of those registrations, so a registration
/// adds to it and its removal restores it. The document selector of a registration is not applied, because the provider
/// sends a request only for a document of its own language. A registration of any other method changes nothing.
/// </remarks>
internal sealed class DynamicCapabilityMerger
{
	private readonly JsonSerializerOptions _serializerOptions;
	private readonly ILogger _logger;

	/// <param name="logger">The logger that receives the registrations the merge skips.</param>
	internal DynamicCapabilityMerger(ILogger logger)
	{
		_logger = logger;
		_serializerOptions = LspSerialization.ForMessages(logger);
	}

	/// <summary>Merges the registrations into the capabilities the server stated.</summary>
	/// <param name="server">The capabilities of the initialize response.</param>
	/// <param name="registrations">The registrations in the order the server made them.</param>
	/// <returns>The negotiated capabilities, equal to the static ones when no registration applies.</returns>
	internal NegotiatedServerCapabilities Merge(ServerCapabilities server, IReadOnlyList<DynamicCapabilityDescriptor> registrations)
	{
		ServerCapabilities effective = server;

		var watchers = new List<FileSystemWatcherPayload>();
		var pullDiagnosticIdentifiers = new List<string?>();

		// The registrations of one method, in the order of the first one, so the overlay of that method reads all of them.
		var overlays = new Dictionary<string, (HonoredDynamicCapability Honored, List<DynamicCapabilityDescriptor> Registrations)>(
			StringComparer.Ordinal
		);

		// The static capabilities as JSON, read once and only when a registration needs them.
		JsonObject? staticCapabilities = null;

		if (server.DiagnosticProvider is { IsSupported: true } staticDiagnostics)
			pullDiagnosticIdentifiers.Add(staticDiagnostics.Identifier);

		foreach (DynamicCapabilityDescriptor registration in registrations)
		{
			if (FindHonored(registration.Method) is not { } honored)
				continue;

			switch (registration.Method)
			{
				case LspMethodNames.DidChangeWatchedFiles:
					AddWatchers(watchers, registration);
					break;

				case LspMethodNames.DocumentDiagnostic:
					AddDiagnosticSource(ref effective, pullDiagnosticIdentifiers, registration);
					break;

				default:
					if (
						!overlays.TryGetValue(
							registration.Method,
							out (HonoredDynamicCapability Honored, List<DynamicCapabilityDescriptor> Registrations) sameMethod
						)
					)
					{
						staticCapabilities ??= SerializeStaticCapabilities(server);
						overlays[registration.Method] = sameMethod = (honored, SeedWithStaticCapability(honored, staticCapabilities));
					}

					sameMethod.Registrations.Add(registration);
					break;
			}
		}

		foreach ((HonoredDynamicCapability honored, List<DynamicCapabilityDescriptor> sameMethod) in overlays.Values)
			effective = Overlay(effective, honored, Combine(sameMethod));

		return NegotiatedServerCapabilitiesConversion.Read(effective) with
		{
			FileWatchers = watchers,
			PullDiagnosticIdentifiers = pullDiagnosticIdentifiers,
		};
	}

	/// <summary>Finds the capability entry for a method.</summary>
	/// <param name="method">The method of a registration.</param>
	/// <returns>The entry, or <see langword="null"/> for a method the client does not honor.</returns>
	internal static HonoredDynamicCapability? FindHonored(string method)
	{
		foreach (HonoredDynamicCapability honored in HonoredDynamicCapability.All)
		{
			if (string.Equals(honored.Method, method, StringComparison.Ordinal))
				return honored;
		}

		return null;
	}

	// The server's own statement of a capability is the first registration of its method, as vscode-languageclient treats it, so a registration
	// of a method that the server also stated adds to the static options instead of replacing them. A flag the server stated as false or
	// left out seeds nothing.
	private static List<DynamicCapabilityDescriptor> SeedWithStaticCapability(HonoredDynamicCapability honored, JsonObject? staticCapabilities)
	{
		if (
			honored.ServerProperty is not { } serverProperty
			|| staticCapabilities is null
			|| !staticCapabilities.TryGetPropertyValue(serverProperty, out JsonNode? stated)
			|| stated is null
			|| stated.GetValueKind() is JsonValueKind.False or JsonValueKind.Null
		)
		{
			return [];
		}

		using var document = JsonDocument.Parse(stated.ToJsonString());

		return [new DynamicCapabilityDescriptor(Id: string.Empty, honored.Method, document.RootElement.Clone())];
	}

	private JsonObject? SerializeStaticCapabilities(ServerCapabilities server)
	{
		try
		{
			return JsonSerializer.SerializeToNode(server, _serializerOptions) as JsonObject;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			_logger.LogWarning(exception, "Skipping the static capabilities of the server when a dynamic registration combines with them.");
			return null;
		}
	}

	// A server that registers one method for several languages sends one registration for each, and each stands until it is
	// unregistered, so the capability holds what all of them state: the lists unite, the flags OR, and the later registration
	// decides the rest. The legend of the semantic tokens does not unite, because the token data of a response indexes into one legend.
	private static DynamicCapabilityDescriptor Combine(List<DynamicCapabilityDescriptor> sameMethod)
	{
		DynamicCapabilityDescriptor last = sameMethod[^1];

		if (sameMethod.Count == 1 || last.Method == LspMethodNames.SemanticTokens)
			return last;

		try
		{
			JsonNode? combined = null;

			foreach (DynamicCapabilityDescriptor registration in sameMethod)
			{
				JsonNode? options = registration.Options is { } element ? JsonNode.Parse(element.GetRawText()) : new JsonObject();
				combined = combined is null ? options : MergeOptions(combined, options);
			}

			using var document = JsonDocument.Parse(combined?.ToJsonString() ?? "{}");
			return last with { Options = document.RootElement.Clone() };
		}
		catch (JsonException)
		{
			// A malformed registration stays the later one's to report when its options are read.
			return last;
		}
	}

	private static JsonNode? MergeOptions(JsonNode current, JsonNode? added)
	{
		switch (current, added)
		{
			case (JsonObject currentObject, JsonObject addedObject):
				foreach ((string name, JsonNode? value) in addedObject)
				{
					if (currentObject.TryGetPropertyValue(name, out JsonNode? existing) && existing is not null && value is not null)
					{
						// An object or an array merges in place, and a node that already has its parent stays where it is.
						JsonNode? merged = MergeOptions(existing, value);

						if (!ReferenceEquals(merged, existing))
							currentObject[name] = merged;
					}
					else
					{
						currentObject[name] = value?.DeepClone();
					}
				}

				return currentObject;

			case (JsonArray currentArray, JsonArray addedArray):
				foreach (JsonNode? item in addedArray)
				{
					if (!currentArray.Any(existing => JsonNode.DeepEquals(existing, item)))
						currentArray.Add(item?.DeepClone());
				}

				return currentArray;

			case (JsonValue currentValue, JsonValue addedValue)
				when currentValue.TryGetValue(out bool currentFlag) && addedValue.TryGetValue(out bool addedFlag):
				return JsonValue.Create(currentFlag || addedFlag);

			default:
				return added?.DeepClone();
		}
	}

	private void AddWatchers(List<FileSystemWatcherPayload> watchers, DynamicCapabilityDescriptor registration)
	{
		if (registration.Options is not { } options)
			return;

		try
		{
			DidChangeWatchedFilesRegistrationOptionsPayload parsed = options.Deserialize<DidChangeWatchedFilesRegistrationOptionsPayload>(
				LspSerialization.ForPayloads()
			);

			foreach (FileSystemWatcherPayload watcher in parsed.Watchers ?? [])
			{
				if (!string.IsNullOrWhiteSpace(watcher.Pattern) && watcher.Kind != WatchKinds.None)
					watchers.Add(watcher);
			}
		}
		catch (JsonException exception)
		{
			_logger.LogWarning(exception, "Skipping the malformed options of the dynamic registration '{Method}'.", registration.Method);
		}
	}

	private void AddDiagnosticSource(ref ServerCapabilities effective, List<string?> identifiers, DynamicCapabilityDescriptor registration)
	{
		DiagnosticProviderCapability? parsed = ReadOverlay(registration, "diagnosticProvider")?.DiagnosticProvider;

		if (parsed is not { IsSupported: true } source)
			return;

		effective = effective with
		{
			DiagnosticProvider = new DiagnosticProviderCapability(
				IsSupported: true,
				effective.DiagnosticProvider?.Identifier,
				WorkspaceDiagnostics: effective.DiagnosticProvider?.WorkspaceDiagnostics == true || source.WorkspaceDiagnostics
			),
		};

		if (!identifiers.Contains(source.Identifier))
			identifiers.Add(source.Identifier);
	}

	private ServerCapabilities Overlay(ServerCapabilities effective, HonoredDynamicCapability honored, DynamicCapabilityDescriptor registration)
	{
		if (honored.ServerProperty is not { } serverProperty || honored.Overlay is not { } apply)
			return effective;

		return ReadOverlay(registration, serverProperty) is { } overlay ? apply(effective, overlay) : effective;
	}

	// The registration options have the shape of the capability member, so the capability converters read them. Absent options read as an
	// empty object, which every converter accepts as "supported".
	private ServerCapabilities? ReadOverlay(DynamicCapabilityDescriptor registration, string serverProperty)
	{
		try
		{
			JsonNode? options = registration.Options is { } element ? JsonNode.Parse(element.GetRawText()) : new JsonObject();
			return new JsonObject { [serverProperty] = options }.Deserialize<ServerCapabilities>(_serializerOptions);
		}
		catch (JsonException exception)
		{
			_logger.LogWarning(exception, "Skipping the malformed options of the dynamic registration '{Method}'.", registration.Method);
			return null;
		}
	}
}

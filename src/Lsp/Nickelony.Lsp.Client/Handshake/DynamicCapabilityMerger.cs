using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Derives the negotiated server capabilities from the capabilities of the initialize response and the dynamic registrations.</summary>
/// <remarks>
/// A registration of a method in <see cref="HonoredDynamicCapability.All"/> overlays the capability it names, in registration order,
/// so the provider reads one flag whether the server stated it statically or registered it. The document selector of a registration is not applied,
/// because the provider sends a request only for a document of its own language. A registration of any other method changes nothing.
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
		var diagnosticIdentifiers = new List<string?>();

		if (server.DiagnosticProvider is { IsSupported: true } staticDiagnostics)
			diagnosticIdentifiers.Add(staticDiagnostics.Identifier);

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
					AddDiagnosticSource(ref effective, diagnosticIdentifiers, registration);
					break;

				default:
					effective = Overlay(effective, honored, registration);
					break;
			}
		}

		return NegotiatedServerCapabilitiesConversion.Read(effective) with
		{
			FileWatchers = watchers,
			DiagnosticIdentifiers = diagnosticIdentifiers,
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

	private void AddWatchers(List<FileSystemWatcherPayload> watchers, DynamicCapabilityDescriptor registration)
	{
		if (registration.Options is not { } options)
			return;

		try
		{
			DidChangeWatchedFilesRegistrationPayload parsed = options.Deserialize<DidChangeWatchedFilesRegistrationPayload>(LspSerialization.ForPayloads());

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

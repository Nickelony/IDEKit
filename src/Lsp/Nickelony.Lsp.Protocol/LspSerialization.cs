using System.Text.Json;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Creates the serializer options for the two JSON formats that a Language Server Protocol peer reads and writes.
/// </summary>
/// <remarks>
/// The message options register the tolerant converters
/// of every server message. Each converter reports the payload problems it recovers from to the logger it receives,
/// so those options are built per caller instead of being shared statically. Both option sets write lower-camel member
/// names for a member without a wire name of its own. The payload options serialize the payloads that a caller builds
/// itself and have no tolerant converter.
/// </remarks>
public static class LspSerialization
{
	// A selection range answer nests one level per syntax ancestor of the position, and a position inside a long call chain passes the default
	// depth of 64. The client formatter bounds its own read of a deep response by this depth as well.
	private const int MaxMessageDepth = 512;

	// The one instance that every payload serialization shares (client capabilities, initialization options, the settings snapshot and
	// outgoing parameters). It is read-only, so a caller that extends the options works on a copy and this instance is never mutated.
	private static readonly JsonSerializerOptions s_payloads = CreatePayloadOptions();

	/// <summary>
	/// Returns the shared, read-only options that write an object a host builds, with lower-camel member names.
	/// </summary>
	/// <remarks>
	/// Read server messages with <see cref="ForMessages"/>: these options carry none of its tolerant converters.
	/// The instance is shared, so a caller that needs other settings copies
	/// it with <c>new JsonSerializerOptions(options)</c> first.
	/// </remarks>
	public static JsonSerializerOptions ForPayloads() => s_payloads;

	/// <summary>
	/// Builds the options for reading every message that a server sends, which also write the requests and
	/// notifications of the host.
	/// </summary>
	/// <param name="logger">The logger that receives the payload problems the tolerant converters recover from.</param>
	/// <returns>A new options instance owned by the caller.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="logger"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The options read the messages of the server tolerantly and match member names without regard to case. They write
	/// the requests and notifications of the host, so an object of the host without wire names goes out with lower-camel
	/// member names. <see cref="ForPayloads"/> writes the same names but reads none of the server messages tolerantly.
	/// </remarks>
	public static JsonSerializerOptions ForMessages(ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(logger);

		var serializerOptions = new JsonSerializerOptions
		{
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			PropertyNameCaseInsensitive = true,
			MaxDepth = MaxMessageDepth,
		};

		// Normalizes an unset JsonElement member to a JSON null so a host-assigned default(JsonElement) cannot make
		// serialization throw.
		serializerOptions.Converters.Add(new JsonElementJsonConverter());
		serializerOptions.Converters.Add(new CompletionResponseJsonConverter(logger));
		serializerOptions.Converters.Add(new DefinitionResponseJsonConverter(logger));
		serializerOptions.Converters.Add(new HoverResponseJsonConverter(logger));
		serializerOptions.Converters.Add(new PublishDiagnosticsParamsJsonConverter(logger));
		serializerOptions.Converters.Add(new CapabilityUnregistrationParamsJsonConverter(logger));

		// List-valued responses whose entries are not wrapped by a feature response type: one malformed entry must
		// not discard the remaining usable entries. Edit-bearing collections require an array root: an empty
		// collection is a legal outcome for them ("nothing to apply"), so degrading a malformed root to an empty
		// collection would turn a broken payload into a successful no-op.
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<LocationPayload>(logger));

		// A folding range without both of its lines names no fold, so it is skipped and the usable ranges stay.
		serializerOptions.Converters.Add(
			new TolerantCollectionJsonConverter<FoldingRangePayload>(
				logger,
				requireArrayRoot: false,
				isUsableElement: static range => range.StartLine is not null && range.EndLine is not null
			)
		);

		// The list responses of the remaining features follow the same rule: an entry that is null or has a member of the wrong type is skipped. An
		// entry that lacks a member stays with that member null, and the reader of the feature decides whether the rest is usable.
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<DocumentHighlightPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<DocumentLinkPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<InlayHintPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<CodeLensPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<InlineValuePayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<HierarchyItemPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<CallHierarchyIncomingCallPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<CallHierarchyOutgoingCallPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<ColorInformationPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<ColorPresentationPayload>(logger));

		// The actions of a showMessageRequest follow the same rule, so one malformed action does not fail the request and lose its message.
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<MessageActionItemPayload>(logger));

		// The answer to a selection range request is positional, one chain for each requested position, so a malformed chain keeps its slot.
		serializerOptions.Converters.Add(new SelectionRangeChainsJsonConverter(logger));

		serializerOptions.Converters.Add(
			new TolerantCollectionJsonConverter<TextEditPayload>(
				logger,
				requireArrayRoot: true,
				isUsableElement: static edit => edit.Range is not null
			)
		);

		serializerOptions.Converters.Add(
			new TolerantCollectionJsonConverter<WorkspaceDocumentChangePayload>(
				logger,
				requireArrayRoot: true,
				isUsableElement: static change => change.TextDocument is not null || change.Kind is not null
			)
		);

		// A pull-diagnostics full report carries the same entries as a push notification, so it skips a malformed one with a
		// warning, since one malformed diagnostic must not fail the report. Its items list keeps a strict root: an empty full report is a legal "no
		// diagnostics" outcome, and a root that degrades to an empty list would turn a broken payload into a silent clear.
		serializerOptions.Converters.Add(
			new TolerantCollectionJsonConverter<DiagnosticPayload>(
				logger,
				requireArrayRoot: true,
				isUsableElement: static diagnostic => diagnostic.Range is not null || diagnostic.Message is not null
			)
		);

		// The document reports of a workspace pull answer, or of one partial result of it, name their document by uri, so a null entry, an entry
		// that is no object and an entry without a uri are skipped with a warning and the other reports stay. The root is strict as well: an empty
		// report is a legal answer, and a root that degrades to an empty list would turn a broken payload into a silent clear.
		serializerOptions.Converters.Add(
			new TolerantCollectionJsonConverter<WorkspaceDocumentDiagnosticReportPayload>(
				logger,
				requireArrayRoot: true,
				isUsableElement: static report => report.Uri is not null
			)
		);

		// Server-request arrays preserve their request positions: the configuration request/response pair is
		// positional, so a null or malformed entry keeps its slot as a placeholder instead of shifting every
		// later answer. The registration arrays are order-insensitive and keep the skip-with-a-warning policy.
		serializerOptions.Converters.Add(new WorkspaceConfigurationItemsJsonConverter(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<CapabilityRegistrationPayload>(logger));
		serializerOptions.Converters.Add(new TolerantCollectionJsonConverter<CapabilityUnregistrationPayload>(logger));

		// Register the tolerant feature converters with the host logger as well, so the skipped-entry warnings they
		// document are not lost when they are instantiated through their parameterless (attribute) constructors.
		serializerOptions.Converters.Add(new CodeActionResponseJsonConverter(logger));
		serializerOptions.Converters.Add(new DocumentSymbolResponseJsonConverter(logger));
		serializerOptions.Converters.Add(new WorkspaceSymbolResponseJsonConverter(logger));
		serializerOptions.Converters.Add(new SignatureHelpPayloadJsonConverter(logger));
		serializerOptions.Converters.Add(new SignatureInformationPayloadJsonConverter(logger));
		serializerOptions.Converters.Add(new InlineCompletionResponseJsonConverter(logger));

		// The markup payload is a member of several payloads, so its converter carries the logger for all of them.
		serializerOptions.Converters.Add(new MarkupContentPayloadJsonConverter(logger));

		return serializerOptions;
	}

	private static JsonSerializerOptions CreatePayloadOptions()
	{
		var serializerOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
		serializerOptions.MakeReadOnly(populateMissingResolver: true);

		return serializerOptions;
	}
}

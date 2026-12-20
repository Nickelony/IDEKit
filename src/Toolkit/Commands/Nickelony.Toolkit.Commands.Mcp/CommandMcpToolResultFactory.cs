using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Builds the result of a tool call: text on success, and on failure an error whose first word is the outcome an agent
/// can act on.
/// </summary>
internal static class CommandMcpToolResultFactory
{
	/// <summary>
	/// The label of a call that names a command an agent may not run, which no <see cref="CommandRunOutcome"/> covers.
	/// </summary>
	internal const string Refused = "Refused";

	/// <summary>
	/// The label of a run whose attachment holds more bytes than the bridge sends,
	/// which no <see cref="CommandRunOutcome"/> covers.
	/// </summary>
	internal const string TooLarge = "TooLarge";

	private static readonly JsonWriterOptions s_writerOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Creates a successful result that holds one text block.</summary>
	internal static CallToolResult CreateText(string text) => new() { Content = [new TextContentBlock { Text = text }] };

	/// <summary>Creates an error result whose text is the label, a colon and the message.</summary>
	internal static CallToolResult CreateError(string label, string message) =>
		new() { IsError = true, Content = [new TextContentBlock { Text = $"{label}: {message}" }] };

	/// <summary>Creates the result of the call that ran a command.</summary>
	/// <param name="result">The result of the run.</param>
	/// <param name="maxAttachmentBytes">
	/// The most bytes that one attachment may hold, or <see langword="null"/> for no bound.
	/// </param>
	/// <param name="maxTextBytes">
	/// The most bytes that the text of the answer may hold, or <see langword="null"/> for no bound.
	/// </param>
	/// <param name="descriptor">The command that ran.</param>
	/// <param name="arguments">The arguments the agent sent.</param>
	/// <remarks>
	/// <para>
	/// A completed run returns its answer as JSON followed by one content block for each attachment,
	/// unless an attachment holds more bytes than <paramref name="maxAttachmentBytes"/>, which is an error
	/// that names the limit. Every other outcome is an error that names the outcome, so an agent tells a missing
	/// command from an unavailable one and from arguments that do not bind.
	/// </para>
	/// <para>
	/// An unknown argument is described by the names the command takes, because the serializer words it with the .NET
	/// type of the host.
	/// </para>
	/// </remarks>
	internal static CallToolResult CreateFromRun(
		CommandRunResult result,
		int? maxAttachmentBytes,
		int? maxTextBytes,
		CommandDescriptor descriptor,
		JsonElement? arguments
	)
	{
		if (result.Outcome != CommandRunOutcome.Completed)
		{
			string message =
				result.Outcome == CommandRunOutcome.InvalidArguments && DescribeUnknownArguments(descriptor, arguments) is { } unknown
					? unknown
					: result.Message ?? "The run ended without a reason.";

			return CreateError(result.Outcome.ToString(), $"{message}{HintAfter(result.Outcome)}");
		}

		if (maxAttachmentBytes is { } maxBytes)
		{
			foreach (CommandAttachment attachment in result.Attachments)
			{
				if (attachment.Data.Length > maxBytes)
				{
					return CreateError(
						TooLarge,

						string.Create(
							CultureInfo.InvariantCulture,
							$"The command ran, but its attachment '{attachment.Name}' holds {attachment.Data.Length:N0} bytes and the bridge sends at most {maxBytes:N0} bytes for one attachment, so it sent none. Ask for less data, for example a smaller image."
						)
					);
				}
			}
		}

		string text = result.Value is { } value ? ToJson(value.WriteTo) : "Completed.";

		if (TooLargeText(text, maxTextBytes) is { } tooLarge)
			return tooLarge;

		var content = new List<ContentBlock> { new TextContentBlock { Text = text } };

		foreach (CommandAttachment attachment in result.Attachments)
			content.Add(ToBlock(attachment));

		return new CallToolResult { Content = content };
	}

	/// <summary>Creates the result of the call that ran a batch.</summary>
	/// <param name="result">The result of the batch.</param>
	/// <param name="request">The batch that ran.</param>
	/// <param name="descriptors">The command of each run of <paramref name="request"/>, in the same order.</param>
	/// <param name="maxTextBytes">
	/// The most bytes that the text of the answer may hold, or <see langword="null"/> for no bound.
	/// </param>
	/// <remarks>
	/// <para>
	/// A completed batch returns one JSON object that says whether the changes were kept and holds the answer of each
	/// run in order, under <c>runs</c>, without the attachments, because one call sends them for one run. Every other
	/// outcome, and a batch whose changes could not be taken back, is an error that names the outcome of the run that
	/// ended the batch, with the message of the runner, which names that run and says what became of the changes.
	/// A batch that failed as a whole, such as one whose revert was refused or did not take back every change, takes a
	/// hint that says what became of the changes in place of the hint of a failed command.
	/// </para>
	/// <para>
	/// An argument that a command lacks is named with the arguments it takes, as for a run of its own, so the .NET type
	/// of the host stays out of the answer. A kept batch whose answers pass the bound still answers which commands ran,
	/// without their answers, because the changes stay and a second call would make them twice.
	/// </para>
	/// </remarks>
	internal static CallToolResult CreateFromBatch(
		CommandBatchResult result,
		CommandBatchRequest request,
		IReadOnlyList<CommandDescriptor> descriptors,
		int? maxTextBytes
	)
	{
		if (result.Outcome != CommandRunOutcome.Completed)
		{
			string message = result.Message ?? "The batch ended without a reason.";

			// A run that never started failed to bind, and the binder words that with the .NET type of the host.
			if (
				result.Outcome == CommandRunOutcome.InvalidArguments
				&& result.FailedRunIndex is { } index
				&& index >= result.Runs.Count
				&& DescribeUnknownArguments(descriptors[index], request.Runs[index].Arguments) is { } unknown
			)
			{
				message = $"Command {index + 1} of {request.Runs.Count}, '{request.Runs[index].CommandId}', cannot run, so no command ran: {unknown}";
			}

			return CreateError(result.Outcome.ToString(), $"{message}{HintAfter(result)}");
		}

		string text = WriteBatch(result, request, withAnswers: true, note: null);

		if (TooLargeText(text, maxTextBytes) is not { } tooLarge)
			return CreateText(text);

		// Nothing was kept, so the agent can ask again for less.
		if (result.Revert == CommandBatchRevertOutcome.Reverted)
			return tooLarge;

		string kept = WriteBatch(
			result,
			request,
			withAnswers: false,
			note: string.Create(
				CultureInfo.InvariantCulture,
				$"The answers hold {Encoding.UTF8.GetByteCount(text):N0} bytes of text and the bridge sends at most {maxTextBytes:N0} bytes, so it left them out. The changes were kept, so do not run the batch again: read the state with a query instead."
			)
		);

		return TooLargeText(kept, maxTextBytes) is null
			? CreateText(kept)
			: CreateError(
				TooLarge,
				"The batch ran and its changes were kept, but even the list of its commands passes the bound of the text the bridge sends. Do not run it again: read the state with a query instead."
			);
	}

	private static string WriteBatch(CommandBatchResult result, CommandBatchRequest request, bool withAnswers, string? note)
	{
		return ToJson(writer =>
		{
			writer.WriteStartObject();
			writer.WriteBoolean("kept", result.Revert != CommandBatchRevertOutcome.Reverted);
			writer.WriteBoolean("preview", request.Preview);
			writer.WriteStartArray("runs");

			for (int index = 0; index < result.Runs.Count; index++)
			{
				writer.WriteStartObject();
				writer.WriteString("id", request.Runs[index].CommandId);

				if (withAnswers && result.Runs[index].Value is { } value)
				{
					writer.WritePropertyName("answer");
					value.WriteTo(writer);
				}

				writer.WriteEndObject();
			}

			writer.WriteEndArray();

			if (note is not null)
				writer.WriteString("note", note);

			writer.WriteEndObject();
		});
	}

	/// <summary>Creates the error for a text above the bound the bridge sends.</summary>
	/// <param name="text">The text to send.</param>
	/// <param name="maxTextBytes">
	/// The most bytes that the text may hold, or <see langword="null"/> for no bound.
	/// </param>
	/// <returns>The <c>TooLarge</c> error, or <see langword="null"/> when the text may go out.</returns>
	internal static CallToolResult? TooLargeText(string text, int? maxTextBytes)
	{
		if (maxTextBytes is not { } maxBytes || text.Length <= maxBytes / 3 || Encoding.UTF8.GetByteCount(text) <= maxBytes)
			return null;

		return CreateError(
			TooLarge,

			string.Create(
				CultureInfo.InvariantCulture,
				$"The answer holds {Encoding.UTF8.GetByteCount(text):N0} bytes of text and the bridge sends at most {maxBytes:N0} bytes, so it sent none. Ask for less data, for example with a filter or a page."
			)
		);
	}

	/// <summary>
	/// Writes JSON for an agent, which reads a quote or a plus as itself and not as a six-character escape that costs
	/// it context.
	/// </summary>
	internal static string ToJson(Action<Utf8JsonWriter> write)
	{
		using var buffer = new MemoryStream();

		using (var writer = new Utf8JsonWriter(buffer, s_writerOptions))
			write(writer);

		return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
	}

	// Names match without regard to case, as binding does, and only the top level is read: a nested record keeps the wording of the serializer.
	private static string? DescribeUnknownArguments(CommandDescriptor descriptor, JsonElement? arguments)
	{
		if (arguments is not { ValueKind: JsonValueKind.Object } sent)
			return null;

		string[] taken =
			descriptor.ParameterSchema.TryGetProperty("properties", out JsonElement properties) && properties.ValueKind == JsonValueKind.Object
				? [.. properties.EnumerateObject().Select(property => property.Name)]
				: [];

		string[] unknown =
		[
			.. sent.EnumerateObject()
				.Select(member => member.Name)
				.Where(name => !taken.Contains(name, StringComparer.OrdinalIgnoreCase))
				.Distinct(StringComparer.OrdinalIgnoreCase),
		];

		if (unknown.Length == 0)
			return null;

		string noun = unknown.Length == 1 ? "argument" : "arguments";
		string takes = taken.Length == 0 ? "It takes no arguments." : $"It takes: {string.Join(", ", taken)}.";

		return $"The command '{descriptor.Id}' has no {noun} {string.Join(", ", unknown.Select(name => $"'{name}'"))}. {takes}";
	}

	// A batch that failed as a whole raised no error of a command, so its hint says what became of the changes instead, and a batch that took
	// its runs back answers for the run that ended it. A batch that ran and tried no revert kept its changes, but its step could not close.
	private static string HintAfter(CommandBatchResult result)
	{
		const string NotTakenBack = " Do not run the batch again, because its changes were not taken back: read the state with a query instead.";

		return result.Revert switch
		{
			CommandBatchRevertOutcome.Reverted => HintAfter(result.Outcome),
			CommandBatchRevertOutcome.Refused =>
				" Nothing was taken back, so the document still holds the changes. Do not run the batch again: read the state with a query instead.",
			CommandBatchRevertOutcome.Incomplete =>
				" The batch was not fully taken back, so the document still holds some or all of its changes. Do not run the batch again: "
					+ "read the state with a query instead.",
			CommandBatchRevertOutcome.Failed => NotTakenBack,
			_ when result.Runs.Count > 0 => NotTakenBack,
			_ when result.FailedRunIndex is null && result.Outcome == CommandRunOutcome.Failed =>
				" The application raised this error as it opened the undo step of the batch, so a change to the call will not fix it.",
			_ => HintAfter(result.Outcome),
		};
	}

	private static string HintAfter(CommandRunOutcome outcome)
	{
		return outcome switch
		{
			CommandRunOutcome.NotFound => " Use list_commands to find an id.",
			CommandRunOutcome.InvalidArguments => " Use describe_command to read the schema of the arguments.",
			CommandRunOutcome.Failed => " The application raised this error while it ran the command, so a change to the call will not fix it.",
			_ => string.Empty,
		};
	}

	private static ContentBlock ToBlock(CommandAttachment attachment)
	{
		var meta = new JsonObject { ["name"] = attachment.Name };

		if (attachment.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
		{
			var image = ImageContentBlock.FromBytes(attachment.Data, attachment.MediaType);
			image.Meta = meta;

			return image;
		}

		if (attachment.MediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
		{
			var audio = AudioContentBlock.FromBytes(attachment.Data, attachment.MediaType);
			audio.Meta = meta;

			return audio;
		}

		return new EmbeddedResourceBlock
		{
			Resource = BlobResourceContents.FromBytes(
				attachment.Data,
				$"attachment:///{Uri.EscapeDataString(attachment.Name)}",
				attachment.MediaType
			),

			Meta = meta,
		};
	}
}

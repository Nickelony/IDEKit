using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a <c>$/progress</c> notification that reports the progress of one unit of work.</summary>
/// <param name="Token">
/// The token, as text, that ties the notification to the progress the server announced. An integer token reads as its
/// invariant decimal text, so the integer <c>1</c> and the string <c>"1"</c> are one token, and the token is written
/// back as a string. Compare tokens ordinally.
/// </param>
/// <param name="Value">The report the notification carries.</param>
/// <remarks>
/// The token is a string or an integer on the wire, and the value is a progress report only for a work-done token,
/// so a notification that carries any other value deserializes to <see langword="null"/>.
/// </remarks>
[JsonConverter(typeof(ProgressParamsJsonConverter))]
public sealed record ProgressParams(string Token, WorkDoneProgressPayload Value);

/// <summary>Represents one work-done progress report: the start of the work, a step of it, or its end.</summary>
/// <param name="Kind">
/// The report kind as the protocol spells it: <c>begin</c>, <c>report</c> or <c>end</c>.
/// The payload of a <see cref="ProgressParams"/> that is read always carries one of them, because its converter
/// drops any other value. A host of <c>Nickelony.Lsp.Provider</c> gets the typed <c>WorkDoneProgressKind</c>
/// on <c>WorkDoneProgress</c>.
/// </param>
/// <param name="Title">
/// The title of the work, which a <c>begin</c> report carries, or <see langword="null"/> when the report has none.
/// </param>
/// <param name="Message">The detail of the current step, or <see langword="null"/> when the report has none.</param>
/// <param name="Percentage">
/// The completed share from 0 to 100, or <see langword="null"/> when the work reports none.
/// </param>
public sealed record WorkDoneProgressPayload(string Kind, string? Title, string? Message, int? Percentage);

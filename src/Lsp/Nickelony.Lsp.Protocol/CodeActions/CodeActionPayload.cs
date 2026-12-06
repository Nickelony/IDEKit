using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one code-action entry, as a response lists it or <c>codeAction/resolve</c> completes it.
/// </summary>
/// <remarks>
/// Every entry of a <see cref="CodeActionResponse"/> has a title, but the answer of <c>codeAction/resolve</c> binds
/// straight into this type, so a resolved entry can lack it. <c>edit</c> and <c>command</c> can each be present.
/// <c>data</c> is an opaque detached clone for <c>codeAction/resolve</c>.
/// </remarks>
public sealed record CodeActionPayload
{
	/// <summary>
	/// The human-readable action title, or <see langword="null"/> when a <c>codeAction/resolve</c> answer leaves it
	/// out; every entry of a <see cref="CodeActionResponse"/> has one.
	/// </summary>
	[JsonPropertyName("title")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Title { get; init; }

	/// <summary>
	/// The protocol action kind (for example <c>quickfix</c>), or <see langword="null"/> when the server omitted it.
	/// </summary>
	[JsonPropertyName("kind")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Kind { get; init; }

	/// <summary>
	/// Whether the server marks this action as preferred, or <see langword="null"/> when the server omitted the flag.
	/// </summary>
	[JsonPropertyName("isPreferred")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? IsPreferred { get; init; }

	/// <summary>
	/// The workspace edit the action applies, or <see langword="null"/> when the action carries only a command.
	/// </summary>
	[JsonPropertyName("edit")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public WorkspaceEditPayload? Edit { get; init; }

	/// <summary>
	/// The command the server attached to the action, or <see langword="null"/> when the action carries no command.
	/// </summary>
	/// <remarks>
	/// An action may carry an edit and a command; the command is expected to run after the edit is applied.
	/// </remarks>
	[JsonPropertyName("command")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CommandPayload? Command { get; init; }

	/// <summary>
	/// The opaque server state the action carries for <c>codeAction/resolve</c>,
	/// or <see langword="null"/> when the server sent none.
	/// </summary>
	/// <remarks>
	/// The element is a detached clone and stays valid after its source document is disposed; hosts that resolve
	/// actions should send it back unchanged.
	/// </remarks>
	[JsonPropertyName("data")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	[JsonConverter(typeof(JsonElementJsonConverter))]
	public JsonElement? Data { get; init; }

	/// <summary>The diagnostics the action addresses, or <see langword="null"/> when the server omitted them.</summary>
	/// <remarks>
	/// An attached empty list stays an empty list.
	/// </remarks>
	[JsonPropertyName("diagnostics")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<DiagnosticPayload>? Diagnostics { get; init; }

	/// <summary>
	/// The disabled state the server attached to the action, or <see langword="null"/> when the action is enabled.
	/// </summary>
	/// <remarks>
	/// A disabled action stays representable so hosts can gray it out or withhold it.
	/// </remarks>
	[JsonPropertyName("disabled")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CodeActionDisabledPayload? Disabled { get; init; }
}

/// <summary>Marks a code action as disabled together with the reason the server supplied.</summary>
/// <param name="Reason">
/// The user-facing reason the action is disabled, or <see langword="null"/> when the server sent none.
/// </param>
public readonly record struct CodeActionDisabledPayload([property: JsonPropertyName("reason")] string? Reason);

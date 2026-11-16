using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the text-document synchronization capability advertised by the server.</summary>
/// <param name="Kind">The negotiated synchronization kind.</param>
[JsonConverter(typeof(TextDocumentSyncCapabilityJsonConverter))]
internal readonly record struct TextDocumentSyncCapability(TextDocumentSyncKind Kind)
{
	/// <summary>
	/// Whether the server asked for <c>textDocument/didOpen</c> and <c>textDocument/didClose</c>,
	/// or <see langword="null"/> when the value was built without stating it.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A read never produces <see langword="null"/>. An <c>openClose</c> member that is absent
	/// or not <see langword="true"/> reads as <see langword="false"/>, because the specification then sends no open
	/// and close.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The number form reads as <see langword="true"/>
	/// for <see cref="TextDocumentSyncKind.Full"/> and <see cref="TextDocumentSyncKind.Incremental"/>,
	/// and as <see langword="false"/> for <see cref="TextDocumentSyncKind.None"/>. A number the reader
	/// does not recognize reads as <see cref="TextDocumentSyncKind.None"/> too.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Writing uses the number form only when the number says what this member and <see cref="Save"/> state.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A synchronizing kind that leaves this member unset and states a <see cref="Save"/> the number
	/// form does not say is written as an object without <c>openClose</c>, which reads as <see langword="false"/>.
	/// Set it to <see langword="true"/> there.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	internal bool? OpenClose { get; init; }

	/// <summary>
	/// What the server asked for in its <c>save</c> option, or <see langword="null"/> when it asked
	/// for no <c>textDocument/didSave</c>.
	/// </summary>
	/// <remarks>
	/// The wire accepts a boolean or an options object;
	/// both forms read as a value here, and <see langword="false"/> reads as <see langword="null"/>.
	/// The number form of <see cref="TextDocumentSyncKind.Full"/> or <see cref="TextDocumentSyncKind.Incremental"/>
	/// reads as a value without the saved text, and the number form of <see cref="TextDocumentSyncKind.None"/> reads
	/// as <see langword="null"/>.
	/// </remarks>
	internal SaveOptionsPayload? Save { get; init; }

	/// <summary>
	/// Whether the server wants a <c>textDocument/willSave</c> notification before a document is saved.
	/// </summary>
	internal bool WillSave { get; init; }

	/// <summary>
	/// Whether the server answers a <c>textDocument/willSaveWaitUntil</c> request with the edits to apply
	/// before a document is saved.
	/// </summary>
	internal bool WillSaveWaitUntil { get; init; }
}

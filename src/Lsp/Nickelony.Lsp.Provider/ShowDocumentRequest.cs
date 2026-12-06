using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>A document or resource that the server asks the host to show.</summary>
/// <param name="Uri">The URI as the server sent it.</param>
/// <param name="DocumentUri">
/// The URI as a document, or <see langword="null"/> when the text is no URI the library can name: malformed text,
/// a file URI with a remote authority that <see cref="LanguageServerFeatureProviderOptions.FileUriAuthority"/> refuses,
/// a stream or a device name. A web address such as <c>https</c> is a <see cref="DocumentUri"/> whose
/// <see cref="DocumentUri.LocalPath"/> is <see langword="null"/>.
/// </param>
/// <param name="IsExternal">
/// Whether the server asked for an external program, such as a web browser (the protocol <c>external</c> flag);
/// a request without it can still name a web address.
/// </param>
/// <param name="TakeFocus">Whether the shown document takes the focus.</param>
/// <param name="Selection">
/// The range to select in the document, or <see langword="null"/> for none. It is in the host's line numbering
/// when the provider holds the text of the document, and otherwise as the server counted it.
/// </param>
public sealed record ShowDocumentRequest(string Uri, DocumentUri? DocumentUri, bool IsExternal, bool TakeFocus, TextPositionRange? Selection);

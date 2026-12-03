using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>A document or resource that the server asks the host to show.</summary>
/// <param name="Uri">The URI as the server sent it.</param>
/// <param name="DocumentUri">
/// The URI as a document, or <see langword="null"/> when it is no document URI,
/// such as a <c>https</c> address for a web browser. A URI with a remote authority becomes
/// what <see cref="LanguageServerFeatureProviderOptions.FileUriAuthority"/> decides.
/// </param>
/// <param name="IsExternal">
/// Whether the URI is for an external program, such as a web browser, and not for an editor of the host.
/// </param>
/// <param name="TakeFocus">Whether the shown document takes the focus.</param>
/// <param name="Selection">
/// The range to select in the document, or <see langword="null"/> for none. It is in the host's line numbering
/// when the provider holds the text of the document, and otherwise as the server counted it.
/// </param>
public sealed record ShowDocumentRequest(string Uri, DocumentUri? DocumentUri, bool IsExternal, bool TakeFocus, TextPositionRange? Selection);

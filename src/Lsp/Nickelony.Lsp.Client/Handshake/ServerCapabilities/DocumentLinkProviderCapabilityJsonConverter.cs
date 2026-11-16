using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the <c>documentLinkProvider</c> capability.</summary>
internal sealed class DocumentLinkProviderCapabilityJsonConverter : ResolvableProviderCapabilityJsonConverter<DocumentLinkProviderCapability>
{
	/// <inheritdoc/>
	protected override DocumentLinkProviderCapability Create(bool isSupported, bool? resolveProvider) => new(isSupported, resolveProvider);

	/// <inheritdoc/>
	protected override bool IsSupported(DocumentLinkProviderCapability capability) => capability.IsSupported;

	/// <inheritdoc/>
	protected override bool? ResolveProvider(DocumentLinkProviderCapability capability) => capability.ResolveProvider;
}

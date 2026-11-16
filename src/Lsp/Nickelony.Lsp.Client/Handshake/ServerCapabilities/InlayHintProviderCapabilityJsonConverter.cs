using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the <c>inlayHintProvider</c> capability.</summary>
internal sealed class InlayHintProviderCapabilityJsonConverter : ResolvableProviderCapabilityJsonConverter<InlayHintProviderCapability>
{
	/// <inheritdoc/>
	protected override InlayHintProviderCapability Create(bool isSupported, bool? resolveProvider) => new(isSupported, resolveProvider);

	/// <inheritdoc/>
	protected override bool IsSupported(InlayHintProviderCapability capability) => capability.IsSupported;

	/// <inheritdoc/>
	protected override bool? ResolveProvider(InlayHintProviderCapability capability) => capability.ResolveProvider;
}

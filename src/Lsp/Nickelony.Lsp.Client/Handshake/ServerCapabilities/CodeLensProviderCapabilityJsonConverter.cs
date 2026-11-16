using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the <c>codeLensProvider</c> capability.</summary>
internal sealed class CodeLensProviderCapabilityJsonConverter : ResolvableProviderCapabilityJsonConverter<CodeLensProviderCapability>
{
	/// <inheritdoc/>
	protected override CodeLensProviderCapability Create(bool isSupported, bool? resolveProvider) => new(isSupported, resolveProvider);

	/// <inheritdoc/>
	protected override bool IsSupported(CodeLensProviderCapability capability) => capability.IsSupported;

	/// <inheritdoc/>
	protected override bool? ResolveProvider(CodeLensProviderCapability capability) => capability.ResolveProvider;
}

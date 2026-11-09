namespace Nickelony.Lsp.Protocol;

/// <summary>Converts the <c>codeActionProvider</c> capability.</summary>
internal sealed class CodeActionProviderCapabilityJsonConverter : ResolvableProviderCapabilityJsonConverter<CodeActionProviderCapability>
{
	/// <inheritdoc/>
	protected override CodeActionProviderCapability Create(bool isSupported, bool? resolveProvider) => new(isSupported, resolveProvider);

	/// <inheritdoc/>
	protected override bool IsSupported(CodeActionProviderCapability capability) => capability.IsSupported;
}

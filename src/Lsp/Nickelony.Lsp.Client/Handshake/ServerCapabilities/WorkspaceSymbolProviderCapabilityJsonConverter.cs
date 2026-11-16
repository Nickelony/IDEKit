using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the <c>workspaceSymbolProvider</c> capability.</summary>
internal sealed class WorkspaceSymbolProviderCapabilityJsonConverter : ResolvableProviderCapabilityJsonConverter<WorkspaceSymbolProviderCapability>
{
	/// <inheritdoc/>
	protected override WorkspaceSymbolProviderCapability Create(bool isSupported, bool? resolveProvider) => new(isSupported, resolveProvider);

	/// <inheritdoc/>
	protected override bool IsSupported(WorkspaceSymbolProviderCapability capability) => capability.IsSupported;

	/// <inheritdoc/>
	protected override bool? ResolveProvider(WorkspaceSymbolProviderCapability capability) => capability.ResolveProvider;
}

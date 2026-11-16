using Nickelony.CodeKit.LanguageFeatures.Refresh;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Maps the feature of a server refresh request onto the feature the provider asks the host to request again.
/// </summary>
/// <remarks>
/// The mapping is explicit instead of a cast, so the numbers of the two enums stay independent. The semantic tokens
/// and the pull diagnostics have no host feature, because the provider refreshes them through their own sources.
/// </remarks>
internal static class ServerRefreshKindConversion
{
	/// <summary>Resolves a feature of the client to the matching feature of the host.</summary>
	/// <param name="kind">The feature the server asked about.</param>
	/// <returns>The matching feature.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="kind"/> has no host feature or is not defined.
	/// </exception>
	internal static FeatureRefreshKinds ToFeatureRefreshKind(ServerRefreshKind kind)
	{
		return kind switch
		{
			ServerRefreshKind.InlayHints => FeatureRefreshKinds.InlayHints,
			ServerRefreshKind.CodeLenses => FeatureRefreshKinds.CodeLenses,
			ServerRefreshKind.InlineValues => FeatureRefreshKinds.InlineValues,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The feature must be a defined value."),
		};
	}
}

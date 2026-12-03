namespace Nickelony.Lsp.Provider;

/// <summary>
/// Decides whether a changed workspace path is a configuration file of the language, from the profile's names
/// and its hook.
/// </summary>
/// <remarks>
/// A path is a configuration
/// file when its file name equals a name of <see cref="LanguageServerProfile.ConfigurationFileNames"/>
/// under the file comparison of the provider's <see cref="LanguageServerFeatureProviderOptions.IdentityPolicy"/>,
/// which is the comparison the workspace watchers apply,
/// or when <see cref="LanguageServerProfileHooks.IsConfigurationPath"/> accepts it. The hook runs only for a path
/// the names do not accept.
/// </remarks>
internal static class ConfigurationPathRule
{
	/// <summary>Creates the rule of a profile.</summary>
	/// <param name="names">The configuration file names of the profile.</param>
	/// <param name="hook">The configuration-path hook of the profile.</param>
	/// <param name="pathComparison">The file comparison of the provider's document identity.</param>
	/// <returns>
	/// <paramref name="hook"/> itself when <paramref name="names"/> is empty; otherwise, a rule that accepts a path
	/// a name selects before it asks the hook.
	/// </returns>
	internal static Func<string, bool> Create(IReadOnlyList<string> names, Func<string, bool> hook, LocalPathComparisonPolicy pathComparison)
	{
		if (names.Count == 0)
			return hook;

		return path =>
		{
			string fileName = Path.GetFileName(path);

			foreach (string name in names)
			{
				if (string.Equals(fileName, name, pathComparison.Comparison))
					return true;
			}

			return hook(path);
		};
	}
}

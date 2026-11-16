using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Builds the answer to a <c>workspace/configuration</c> request from the cached settings snapshot.</summary>
internal static class ConfigurationResponseBuilder
{
	/// <summary>Builds the configuration response payload requested by the language server.</summary>
	/// <param name="parameters">The requested configuration sections.</param>
	/// <param name="settings">
	/// The cache whose snapshot answers the sections; a request without items does not read it.
	/// </param>
	/// <param name="logger">The logger for the sections that cannot be answered.</param>
	/// <param name="describeSection">
	/// Writes the section name that a log line carries, which may cut a name the server supplied.
	/// </param>
	/// <returns>
	/// The configuration response elements in request order, one per requested entry;
	/// a <see langword="null"/> or malformed request entry is answered with <see langword="null"/>.
	/// </returns>
	internal static JsonElement?[] Build(
		WorkspaceConfigurationParams parameters,
		SettingsSnapshotCache settings,
		ILogger logger,
		Func<string, string?> describeSection
	)
	{
		WorkspaceConfigurationItemPayload[] items = parameters.Items ?? [];

		if (items.Length == 0)
			return [];

		try
		{
			JsonElement settingsElement = settings.Current;
			var results = new JsonElement?[items.Length];

			for (int i = 0; i < items.Length; i++)
			{
				// A null or malformed request entry has no section to resolve, and the placeholder keeps the
				// response aligned one-for-one with the request as LSP requires.
				if (items[i].IsMalformed)
				{
					results[i] = null;
					continue;
				}

				string? section = items[i].Section;

				JsonElement scopedSettings =
					items[i].ScopeUri is { } scopeUri && settings.ForScope(scopeUri) is { } resourceSettings ? resourceSettings : settingsElement;

				try
				{
					results[i] = JsonConfigurationSectionReader.GetSection(scopedSettings, section);
				}
				catch (Exception exception)
				{
					logger.LogWarning(
						exception,
						"Failed to extract workspace/configuration section '{Section}'; returning null for that section.",
						string.IsNullOrWhiteSpace(section) ? "<root>" : describeSection(section)
					);

					results[i] = null;
				}
			}

			return results;
		}
		catch (Exception exception)
		{
			logger.LogWarning(
				exception,
				"Failed to build the workspace/configuration response; returning null values for {SectionCount} requested section(s).",
				items.Length
			);

			return new JsonElement?[items.Length];
		}
	}
}

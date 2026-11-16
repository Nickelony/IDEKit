using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// A settings document for the evolution tests: a set, an ordered list and a map beside a name and a number.
/// </summary>
internal sealed class FakeEvolvingSettings
{
	public string Name { get; set; } = "default";

	public int Size { get; set; } = 10;

	public List<string> Recent { get; set; } = [];

	public List<string> Order { get; set; } = [];

	public Dictionary<string, string> Shortcuts { get; set; } = [];

	internal static JsonTypeInfo<FakeEvolvingSettings> TypeInfo { get; } =
		(JsonTypeInfo<FakeEvolvingSettings>)
			new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() }.GetTypeInfo(
				typeof(FakeEvolvingSettings)
			);

	internal static FakeEvolvingSettings Clamp(FakeEvolvingSettings settings)
	{
		settings.Size = Math.Clamp(settings.Size, 1, 100);
		return settings;
	}
}

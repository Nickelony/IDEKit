using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// A settings document for the tests, serialized by reflection: a name and a number the normalize step clamps.
/// </summary>
internal sealed class FakeSettings
{
	public string Name { get; set; } = "default";

	public int Size { get; set; } = 10;

	internal static JsonTypeInfo<FakeSettings> TypeInfo { get; } =
		(JsonTypeInfo<FakeSettings>)
			new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() }.GetTypeInfo(
				typeof(FakeSettings)
			);

	/// <summary>The same document for a host that lets the file hold comments.</summary>
	internal static JsonTypeInfo<FakeSettings> CommentedTypeInfo { get; } =
		(JsonTypeInfo<FakeSettings>)
			new JsonSerializerOptions
			{
				WriteIndented = true,
				ReadCommentHandling = JsonCommentHandling.Skip,
				TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
			}.GetTypeInfo(typeof(FakeSettings));

	internal static FakeSettings Clamp(FakeSettings settings)
	{
		settings.Size = Math.Clamp(settings.Size, 1, 100);
		return settings;
	}
}

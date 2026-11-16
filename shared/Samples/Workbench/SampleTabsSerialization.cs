using System.Text.Json.Serialization;

namespace Nickelony.Samples;

/// <summary>
/// The generated serialization metadata of <see cref="SampleTabsState"/>, so the state file is read and written
/// without reflection.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(SampleTabsState))]
internal sealed partial class SampleTabsSerialization : JsonSerializerContext;

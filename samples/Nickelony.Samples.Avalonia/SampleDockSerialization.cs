using System.Text.Json.Serialization;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// The generated serialization metadata of <see cref="SampleDockLayout"/>, so the state file is read and written
/// without reflection.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(SampleDockLayout))]
internal sealed partial class SampleDockSerialization : JsonSerializerContext;

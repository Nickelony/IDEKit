using System.Text.Json.Serialization;
using Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// The generated serialization metadata of <see cref="SampleDockLayout"/>, so the state file and the panels of a saved layout are read
/// and written without reflection.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(SampleDockLayout))]
[JsonSerializable(typeof(IReadOnlyList<DockedPanelState>))]
internal sealed partial class SampleDockSerialization : JsonSerializerContext;

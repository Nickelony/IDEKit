using System.Text.Json.Serialization;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.Settings.KeyBindings.Tests;

/// <summary>
/// The metadata that a host which compiles ahead of time generates for the override document, with the options the
/// reflection store uses, so a test pins that the document needs no converter of the package.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(KeyBindingOverrides))]
internal sealed partial class TestKeyBindingOverridesContext : JsonSerializerContext;

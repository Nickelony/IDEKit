using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a capability that may be advertised as either a boolean or an object.</summary>
[JsonConverter(typeof(SupportedCapabilityJsonConverter))]
public readonly record struct SupportedCapability(bool IsSupported);

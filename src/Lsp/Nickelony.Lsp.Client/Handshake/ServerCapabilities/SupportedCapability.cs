using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents a capability that may be advertised as either a boolean or an object.</summary>
[JsonConverter(typeof(SupportedCapabilityJsonConverter))]
internal readonly record struct SupportedCapability(bool IsSupported);

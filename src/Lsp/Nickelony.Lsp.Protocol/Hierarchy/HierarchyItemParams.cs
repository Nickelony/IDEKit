using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// The parameters of the requests
/// that expand one item of a hierarchy: <c>callHierarchy/incomingCalls</c>, <c>callHierarchy/outgoingCalls</c>,
/// <c>typeHierarchy/supertypes</c> and <c>typeHierarchy/subtypes</c>.
/// </summary>
/// <param name="Item">The item to expand, as the server listed it.</param>
public readonly record struct HierarchyItemParams([property: JsonPropertyName("item")] HierarchyItemPayload Item);

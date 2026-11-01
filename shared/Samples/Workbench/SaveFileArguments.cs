using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that saves a document.</summary>
/// <param name="Path">The document to save.</param>
internal sealed record SaveFileArguments([property: Description("The full path of an open document. Omit it to save the active document.")] string? Path = null);

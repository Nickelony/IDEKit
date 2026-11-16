using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// One scope of a <see cref="FunctionCallGraph"/>: a declared function, or the top-level code of the text.
/// </summary>
/// <param name="Index">The position of the scope in <see cref="FunctionCallGraph.Scopes"/>.</param>
/// <param name="Name">The name of the function, or the name of the main chunk.</param>
/// <param name="Chunk">Whether the scope is the top-level code.</param>
/// <param name="Range">
/// The range from the start of the header to the end of the body; the whole text for the main chunk.
/// </param>
/// <param name="NameRange">The range of the declared name; empty at the start of the text for the main chunk.</param>
/// <param name="Detail">The signature of the function.</param>
internal sealed record CallScope(int Index, string Name, bool Chunk, TextRange Range, TextRange NameRange, string Detail);

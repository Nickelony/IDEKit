namespace Nickelony.Samples;

/// <summary>What the command that renames the symbol at the caret answers: how far the rename reached.</summary>
/// <param name="Documents">The number of documents the rename changed.</param>
internal sealed record RenamedSymbol(int Documents);

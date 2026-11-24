using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>A block of a document that a find can be limited to, such as a section or a function.</summary>
/// <param name="Name">The name that the list of scopes shows for the block.</param>
/// <param name="Range">The text that the block covers.</param>
public readonly record struct FindBlock(string Name, TextRange Range);

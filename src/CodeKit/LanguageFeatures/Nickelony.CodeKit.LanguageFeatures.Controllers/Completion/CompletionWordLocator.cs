using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>Locates the word being typed at a caret offset within a document snapshot.</summary>
/// <param name="snapshot">The document snapshot to inspect.</param>
/// <param name="caretOffset">The zero-based caret offset, already validated against the snapshot.</param>
/// <returns>The word being typed and the range it occupies.</returns>
/// <remarks>
/// A host with its own word rule returns a <see cref="CompletionWordSpan"/> from the locator it gives to
/// <see cref="CompletionSessionKernel"/>. The locator must be thread-safe when the kernel is shared between callers.
/// </remarks>
public delegate CompletionWordSpan CompletionWordLocator(ITextSnapshot snapshot, int caretOffset);

using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Contains the outcome of a text that went into a document and its file together.</summary>
/// <param name="Written">The document after the write, or <see langword="null"/> when it failed.</param>
/// <param name="Failure">Why the write failed, or <see langword="null"/> when it succeeded.</param>
/// <param name="HasChanged">
/// Whether the document or its file can hold something else than before, which a write that failed mostly prevents.
/// </param>
internal sealed record DocumentWriteResult(DocumentSnapshot? Written, DocumentOperationFailure? Failure, bool HasChanged);

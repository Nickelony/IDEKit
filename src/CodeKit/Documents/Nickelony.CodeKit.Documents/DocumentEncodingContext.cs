using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Carries what <see cref="DocumentOpenOptions.SelectNoBomEncodings"/> decides from: the document of one file
/// and the bytes of its read.
/// </summary>
/// <param name="DocumentUri">The <c>file</c> URI of the document whose file was read.</param>
/// <param name="Bytes">The bytes of the read that the decode uses.</param>
public readonly record struct DocumentEncodingContext(DocumentUri DocumentUri, ReadOnlyMemory<byte> Bytes);

namespace Nickelony.Toolkit.Commands;

/// <summary>A named binary answer of a command, such as the image of a viewport capture.</summary>
/// <param name="Name">The name of the attachment, for example a file name.</param>
/// <param name="MediaType">The media type of <paramref name="Data"/>, for example <c>image/png</c>.</param>
/// <param name="Data">The content. The attachment keeps the memory it is given, so the handler does not reuse the buffer.</param>
public sealed record CommandAttachment(string Name, string MediaType, ReadOnlyMemory<byte> Data);

namespace Nickelony.Toolkit.Commands;

/// <summary>A named binary answer of a command, such as the image of a viewport capture.</summary>
/// <remarks>
/// Two attachments are equal only when they are the same instance, because the memory of <see cref="Data"/> compares
/// by identity.
/// </remarks>
public sealed class CommandAttachment
{
	/// <param name="name">The name of the attachment, for example a file name.</param>
	/// <param name="mediaType">The media type of <paramref name="data"/>, for example <c>image/png</c>.</param>
	/// <param name="data">
	/// The content. The attachment keeps the memory it is given, so the handler does not reuse the buffer.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> or <paramref name="mediaType"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandAttachment(string name, string mediaType, ReadOnlyMemory<byte> data)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentException.ThrowIfNullOrWhiteSpace(mediaType);

		Name = name;
		MediaType = mediaType;
		Data = data;
	}

	/// <summary>The name of the attachment, for example a file name.</summary>
	public string Name { get; }

	/// <summary>The media type of <see cref="Data"/>, for example <c>image/png</c>.</summary>
	public string MediaType { get; }

	/// <summary>The content of the attachment.</summary>
	public ReadOnlyMemory<byte> Data { get; }
}

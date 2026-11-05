namespace Nickelony.Toolkit.Commands;

/// <summary>What a handler receives from the runner beside its arguments: the place to attach binary answers.</summary>
/// <remarks>
/// The runner creates one context per run and reads its attachments when the handler returns. The constructor is public so a host can test a handler
/// without a runner. Members are safe to call from any thread, because a handler may resume on one other than it started on.
/// </remarks>
public sealed class CommandContext
{
	private readonly object _sync = new();
	private readonly List<CommandAttachment> _attachments = [];

	/// <summary>The attachments added so far, in the order they were added.</summary>
	public IReadOnlyList<CommandAttachment> Attachments
	{
		get
		{
			lock (_sync)
				return [.. _attachments];
		}
	}

	/// <summary>Adds an attachment to the answer of the run.</summary>
	/// <param name="name">The name of the attachment, for example a file name.</param>
	/// <param name="mediaType">The media type of <paramref name="data"/>, for example <c>image/png</c>.</param>
	/// <param name="data">The content. The context keeps the memory it is given, so the handler does not reuse the buffer.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> or <paramref name="mediaType"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public void Attach(string name, string mediaType, ReadOnlyMemory<byte> data)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentException.ThrowIfNullOrWhiteSpace(mediaType);

		lock (_sync)
			_attachments.Add(new CommandAttachment(name, mediaType, data));
	}
}

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Carries the choices of a <see cref="CommandMcpServer"/> beyond the runner and the rule that picks the commands an agent reaches.
/// </summary>
public sealed record CommandMcpServerOptions
{
	private const int DefaultMaxAttachmentBytes = 3 * 1024 * 1024;

	private int? _maxAttachmentBytes = DefaultMaxAttachmentBytes;

	/// <summary>The options with every member at its default: no text of the host for the agent, and the default bound on an attachment.</summary>
	public static CommandMcpServerOptions Default { get; } = new();

	/// <summary>Text for the agent about the application, such as what a coordinate means, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// The server appends it to its own instructions about the tools, which every agent receives when it connects.
	/// </remarks>
	public string? Instructions { get; init; }

	/// <summary>
	/// The most bytes one attachment of a run may hold before the bridge withholds the answer; defaults to 3 MiB, and <see langword="null"/> sets
	/// no bound.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// <para>
	/// The bridge sends an attachment as base64, which is a third larger than the bytes, and a model service refuses an image above 5 MB of base64.
	/// The default stays under that with room for the rest of the answer.
	/// </para>
	/// <para>
	/// A run that attaches more has already run, so a command that changes state has changed it. The agent gets a <c>TooLarge</c> tool error
	/// that names the limit and no attachment, and a host that bounds the bytes itself, as an image capture does, never reaches it.
	/// </para>
	/// </remarks>
	public int? MaxAttachmentBytes
	{
		get => _maxAttachmentBytes;
		init
		{
			if (value is <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The attachment maximum must be a positive byte count, or null for no bound."
				);
			}

			_maxAttachmentBytes = value;
		}
	}
}

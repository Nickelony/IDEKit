namespace Nickelony.Toolkit.Commands;

/// <summary>
/// What a handler receives from the runner beside its arguments: the place to report progress and to attach
/// binary answers.
/// </summary>
/// <remarks>
/// The runner creates one context per run and reads its attachments when the handler returns. The constructor is public
/// so a host can test a handler without a runner. Members are safe to call from any thread, because a handler
/// may resume on one other than it started on.
/// </remarks>
public sealed class CommandContext
{
	private readonly object _sync = new();
	private readonly List<CommandAttachment> _attachments = [];
	private readonly IProgress<CommandProgress>? _progress;

	/// <param name="progress">Receives each report of the handler, or <see langword="null"/> to drop them.</param>
	public CommandContext(IProgress<CommandProgress>? progress = null) => _progress = progress;

	/// <summary>The attachments added so far, in the order they were added.</summary>
	public IReadOnlyList<CommandAttachment> Attachments
	{
		get
		{
			lock (_sync)
				return [.. _attachments];
		}
	}

	/// <summary>
	/// Reports how far the command is, to the progress surface of the host and, for an agent, to the client that waits.
	/// </summary>
	/// <param name="fraction">
	/// The fraction done, clamped to the range from 0 to 1, or <see langword="null"/> while the amount of work
	/// is unknown.
	/// </param>
	/// <param name="message">The status line to show, or <see langword="null"/> to keep the previous one.</param>
	/// <remarks>
	/// A report that nobody listens to costs nothing. A listener that throws never reaches the handler.
	/// </remarks>
	public void Report(double? fraction, string? message = null)
	{
		if (_progress is not { } progress)
			return;

		var report = new CommandProgress(fraction is { } value && !double.IsNaN(value) ? Math.Clamp(value, 0, 1) : null, message);

		// A listener that throws is the host's defect, and the command goes on.
		_ = CallbackContainment.TryRun(() => progress.Report(report), reportFault: _ => { });
	}

	/// <summary>Adds an attachment to the answer of the run.</summary>
	/// <param name="name">The name of the attachment, for example a file name.</param>
	/// <param name="mediaType">The media type of <paramref name="data"/>, for example <c>image/png</c>.</param>
	/// <param name="data">
	/// The content. The context keeps the memory it is given, so the handler does not reuse the buffer.
	/// </param>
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

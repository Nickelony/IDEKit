using System.Runtime.ExceptionServices;

namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Selects what <see cref="AtomicFileWriter"/> expects to find at the destination.</summary>
/// <remarks>
/// The enum can grow as the writer learns another expectation of the destination, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum AtomicWriteMode
{
	/// <summary>Replaces the destination when a file exists there and creates it otherwise.</summary>
	/// <remarks>
	/// The choice is made from an existence probe. A destination that another writer
	/// created or deleted between the probe and the publish fails the picked operation. The writer then runs
	/// the <see cref="AtomicWriteOptions.CheckPreconditionAsync"/> again, so a check that compares the destination
	/// with what the caller read sees that change, and picks the other operation once. A precondition that declines
	/// ends the write as <see cref="AtomicWriteOutcome.Rejected"/> with the destination as the other writer left it.
	/// </remarks>
	ReplaceOrCreate = 0,

	/// <summary>Replaces the destination and fails when no file exists there.</summary>
	ReplaceExisting,

	/// <summary>
	/// Creates the destination and fails when anything exists there, so a file that appeared meanwhile stays intact.
	/// </summary>
	/// <remarks>
	/// A write that loses the race to another writer, because the destination appeared between the check
	/// and the publish, ends as <see cref="AtomicWriteOutcome.Failed"/> with the other writer's file untouched,
	/// the same as a destination that existed beforehand.
	/// </remarks>
	CreateNew,
}

/// <summary>
/// Configures one <see cref="AtomicFileWriter.WriteAsync"/> or <see cref="AtomicFileWriter.WriteStreamAsync"/> call.
/// </summary>
public sealed record AtomicWriteOptions
{
	private readonly AtomicWriteMode _mode;

	/// <summary>The write with the defaults of every option.</summary>
	public static AtomicWriteOptions Default { get; } = new();

	/// <summary>What the writer expects to find at the destination.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not a member of <see cref="AtomicWriteMode"/>.
	/// </exception>
	/// <remarks>
	/// The default is <see cref="AtomicWriteMode.ReplaceOrCreate"/>.
	/// </remarks>
	public AtomicWriteMode Mode
	{
		get => _mode;
		init => _mode = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Mode), value, "The write mode is not defined.");
	}

	/// <summary>
	/// Decides whether the staged content may still be published, and returns <see langword="false"/>
	/// to reject the write; <see langword="null"/> publishes without a check.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The writer calls it once the content is staged, before each retry of a publish that met
	/// a sharing or lock violation, and before the second pick of <see cref="AtomicWriteMode.ReplaceOrCreate"/>
	/// after a change at the destination. A rejection ends the write as <see cref="AtomicWriteOutcome.Rejected"/>
	/// with the destination untouched. An <see cref="IOException"/> or an <see cref="UnauthorizedAccessException"/>
	/// that it throws ends the write as <see cref="AtomicWriteOutcome.Failed"/>, and any other exception propagates
	/// after the staged file is removed.
	/// </para>
	/// <para>
	/// The writer awaits without the context of the caller. The check therefore runs on a pool thread,
	/// or on the calling thread when nothing before it yielded, and it runs on a pool thread when it follows the delay
	/// of a retry. It touches no object that a thread owns without marshaling to that thread.
	/// </para>
	/// </remarks>
	public Func<CancellationToken, Task<bool>>? CheckPreconditionAsync { get; init; }

	/// <summary>
	/// The modification time, in UTC, that the published file carries, or <see langword="null"/> for the time of the write.
	/// </summary>
	/// <remarks>
	/// The writer stamps the staged file before the publish, so the destination never shows the time of the staging.
	/// A copy or an extraction that keeps the time of its source sets it. The creation time of a replaced file is kept
	/// by the replace on Windows and is not affected.
	/// </remarks>
	public DateTime? LastWriteTimeUtc { get; init; }
}

/// <summary>Classifies how an atomic write ended.</summary>
/// <remarks>
/// The enum can grow as the writer learns another way for a write to end, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum AtomicWriteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The destination holds the complete new content.</summary>
	Written = 1,

	/// <summary>
	/// The <see cref="AtomicWriteOptions.CheckPreconditionAsync"/> declined, and nothing was published.
	/// </summary>
	Rejected = 2,

	/// <summary>The token was canceled before the destination was touched.</summary>
	Canceled = 3,

	/// <summary>
	/// The write did not take effect, so the destination holds the content
	/// it held before, or nothing when it did not exist.
	/// </summary>
	Failed = 4,

	/// <summary>
	/// The publish raised an error that does not say whether it took effect, so the caller reads the destination
	/// to learn what it holds.
	/// </summary>
	PublishStateUnknown = 5,
}

/// <summary>Contains the outcome of an atomic write.</summary>
/// <param name="Outcome">How the write ended.</param>
/// <param name="Exception">
/// The error that ended a <see cref="AtomicWriteOutcome.Failed"/>
/// or <see cref="AtomicWriteOutcome.PublishStateUnknown"/> write.
/// </param>
/// <param name="StagedFilePath">
/// The path of the staged file that holds the only copy of the new content, when the writer kept it because the replace
/// removed the old file and the move into place failed; otherwise, <see langword="null"/>.
/// </param>
public sealed record AtomicWriteResult(AtomicWriteOutcome Outcome, Exception? Exception = null, string? StagedFilePath = null)
{
	/// <summary>
	/// The modification time, in UTC, of the content of an <see cref="AtomicWriteOutcome.Written"/> write; otherwise,
	/// <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The writer reads it from the staged file before the publish. A caller that compares it with the time of the
	/// destination later therefore finds a write of another program that came right after the publish, which a time that it
	/// reads from the destination itself would hide.
	/// </remarks>
	public DateTime? LastWriteTimeUtc { get; init; }

	/// <summary>Throws the exception that matches the outcome, unless the destination holds the complete new content.</summary>
	/// <param name="destinationPath">
	/// The path to name in the message, or <see langword="null"/> to leave it out.
	/// </param>
	/// <param name="cancellationToken">The token to carry on the cancellation that a canceled write throws.</param>
	/// <exception cref="OperationCanceledException">The outcome is <see cref="AtomicWriteOutcome.Canceled"/>.</exception>
	/// <exception cref="IOException">
	/// The write failed with an I/O error and published nothing; the error is rethrown as it is.
	/// </exception>
	/// <exception cref="AtomicWriteException">
	/// The write did not take effect for another reason, or whether it did is not known.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">The write failed because the system refused access.</exception>
	/// <remarks>
	/// <para>
	/// A <see cref="AtomicWriteOutcome.Failed"/> write whose <see cref="Exception"/> is an <see cref="IOException"/> or an
	/// <see cref="UnauthorizedAccessException"/> rethrows that exception with its original stack trace, so its type and
	/// <see cref="Exception.HResult"/> reach the caller unchanged.
	/// </para>
	/// <para>
	/// Every other outcome throws an <see cref="AtomicWriteException"/>, which is an <see cref="IOException"/>, whose
	/// message names the outcome and whose inner exception is <see cref="Exception"/>. A
	/// <see cref="AtomicWriteOutcome.PublishStateUnknown"/> message says that the file could not be written and may hold
	/// its earlier content or the new. When the writer kept <see cref="StagedFilePath"/>, the message says instead that
	/// the file is missing and that the staged file holds the only copy of the new content.
	/// </para>
	/// </remarks>
	public void ThrowIfNotWritten(string? destinationPath = null, CancellationToken cancellationToken = default)
	{
		if (Outcome == AtomicWriteOutcome.Written)
			return;

		if (Outcome == AtomicWriteOutcome.Canceled)
			throw new OperationCanceledException(cancellationToken);

		if (Outcome == AtomicWriteOutcome.Failed && Exception is IOException or UnauthorizedAccessException)
			ExceptionDispatchInfo.Capture(Exception).Throw();

		string target = destinationPath is null ? "The file" : $"The file '{destinationPath}'";

		string message = Outcome switch
		{
			AtomicWriteOutcome.Rejected => $"{target} was not written because its precondition declined the write.",
			AtomicWriteOutcome.PublishStateUnknown => DescribeUnknownPublish(target),
			_ => $"{target} was not written ({Outcome}).",
		};

		throw new AtomicWriteException(Outcome, message, destinationPath, StagedFilePath, innerException: Exception);
	}

	private string DescribeUnknownPublish(string target)
	{
		return StagedFilePath is null
			? $"{target} could not be written, and it may hold its earlier content or the new."
			: $"{target} could not be written and is missing. The only copy of the new content is '{StagedFilePath}'.";
	}
}

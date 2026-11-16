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
	/// the <see cref="AtomicWriteOptions.Precondition"/> again, so a check that compares the destination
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

/// <summary>Configures one <see cref="AtomicFileWriter.WriteAsync"/> call.</summary>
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
	/// The writer calls it once the content is staged, before each retry of a publish that met
	/// a sharing or lock violation, and before the second pick of <see cref="AtomicWriteMode.ReplaceOrCreate"/>
	/// after a change at the destination. A rejection ends the write as <see cref="AtomicWriteOutcome.Rejected"/>
	/// with the destination untouched. An <see cref="IOException"/> or an <see cref="UnauthorizedAccessException"/>
	/// that it throws ends the write as <see cref="AtomicWriteOutcome.Failed"/>, and any other exception propagates
	/// after the staged file is removed.
	/// </remarks>
	public Func<CancellationToken, Task<bool>>? Precondition { get; init; }
}

/// <summary>Classifies how an atomic write ended.</summary>
public enum AtomicWriteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The destination holds the complete new content.</summary>
	Written = 1,

	/// <summary>The <see cref="AtomicWriteOptions.Precondition"/> declined, and nothing was published.</summary>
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
public sealed record AtomicWriteResult(AtomicWriteOutcome Outcome, Exception? Exception = null, string? StagedFilePath = null);

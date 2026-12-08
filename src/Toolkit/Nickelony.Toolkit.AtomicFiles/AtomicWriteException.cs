namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Reports an atomic write that did not leave the complete new content in the destination.</summary>
/// <remarks>
/// <para>
/// <see cref="AtomicWriteResult.ThrowIfNotWritten"/> throws it for every outcome that it neither rethrows nor ends
/// as a cancellation: <see cref="AtomicWriteOutcome.Rejected"/>, <see cref="AtomicWriteOutcome.PublishStateUnknown"/>
/// and any other. It derives from <see cref="IOException"/>, so a <see langword="catch"/> of that type still matches,
/// and a host that wants to say more about one outcome filters on <see cref="Outcome"/>, as in
/// <c>catch (AtomicWriteException { Outcome: AtomicWriteOutcome.PublishStateUnknown })</c>.
/// </para>
/// <para>
/// The message works for any file, and it does not guess why the write failed: a host that knows more, such as which
/// program holds the file, adds that to what it shows. The <see cref="Exception.InnerException"/> is the
/// <see cref="AtomicWriteResult.Exception"/> of the result.
/// </para>
/// </remarks>
public sealed class AtomicWriteException : IOException
{
	internal AtomicWriteException(
		AtomicWriteOutcome outcome,
		string message,
		string? destinationPath,
		string? stagedFilePath,
		Exception? innerException
	)
		: base(message, innerException)
	{
		Outcome = outcome;
		DestinationPath = destinationPath;
		StagedFilePath = stagedFilePath;
	}

	/// <summary>How the write ended.</summary>
	public AtomicWriteOutcome Outcome { get; }

	/// <summary>
	/// The path of the file that was to be written, as the caller named it, or <see langword="null"/> when it named none.
	/// </summary>
	public string? DestinationPath { get; }

	/// <summary>
	/// The path of the staged file that holds the new content, when the writer kept it; otherwise, <see langword="null"/>.
	/// </summary>
	public string? StagedFilePath { get; }
}

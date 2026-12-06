namespace Nickelony.Toolkit.RecycleBin;

/// <summary>Classifies how the send of an item to the recycle bin ended.</summary>
/// <remarks>
/// The enum can grow, so a host that switches over it keeps a default branch and treats a member it does not know as an
/// item that is not in the recycle bin.
/// </remarks>
public enum RecycleOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The item is in the recycle bin, and <see cref="RecycleResult.RecycledPath"/> names its place there.</summary>
	Recycled = 1,

	/// <summary>
	/// The shell would delete the item for good, as for a network share, a removable drive or an item larger than the bin,
	/// so nothing was done and the item is where it was.
	/// </summary>
	Refused = 2,

	/// <summary>
	/// The operation failed, or the item was still in its place afterwards, so the item is where it was.
	/// </summary>
	Failed = 3,

	/// <summary>
	/// The item left its place, but the shell gave no readable place for it in the recycle bin, so where it is cannot be told.
	/// </summary>
	/// <remarks>
	/// The item is most likely in the recycle bin. <see cref="RecycleResult.Failure"/> says when the shell reported the item
	/// as deleted without a place there, which means it may be deleted for good, and a host tells its user so.
	/// </remarks>
	LocationUnknown = 4,
}

/// <summary>Contains how the send of an item to the recycle bin ended, and where the item went.</summary>
/// <param name="Outcome">How the send ended.</param>
/// <param name="RecycledPath">
/// The full path of the item inside the recycle bin, as the shell reports it, which a host keeps as the token that its
/// restore takes; <see langword="null"/> unless <paramref name="Outcome"/> is <see cref="RecycleOutcome.Recycled"/>.
/// </param>
/// <param name="Failure">
/// An <see cref="IOException"/> that names the item and says why it is not in the recycle bin, or the error of the shell
/// that caused it; <see langword="null"/> for <see cref="RecycleOutcome.Recycled"/>.
/// </param>
public sealed record RecycleResult(RecycleOutcome Outcome, string? RecycledPath = null, Exception? Failure = null);

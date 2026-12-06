using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.RecycleBin;

/// <summary>Contains how the send of an item to the recycle bin ended, and where the item went.</summary>
/// <param name="Outcome">How the send ended.</param>
/// <param name="RecycledPath">
/// The full path of the item inside the recycle bin, as the shell reports it, which a host keeps as the token that its
/// restore takes; <see langword="null"/> unless <paramref name="Outcome"/> is <see cref="RecycleOutcome.Recycled"/>.
/// </param>
/// <param name="Failure">
/// An <see cref="IOException"/> that names the item and says why it is not in the recycle bin, or the error of the shell
/// that caused it; <see langword="null"/> for <see cref="RecycleOutcome.Recycled"/> and <see cref="RecycleOutcome.Canceled"/>.
/// </param>
public sealed record RecycleResult(RecycleOutcome Outcome, string? RecycledPath = null, Exception? Failure = null)
{
	/// <summary>Turns what the shell reported about one delete into the result of the send to the recycle bin.</summary>
	/// <param name="path">The full path of the item.</param>
	/// <param name="wouldDeletePermanently">Whether the shell was about to delete the item for good, which the operation stopped.</param>
	/// <param name="error">The error code of the operation, which is negative when it failed.</param>
	/// <param name="aborted">Whether the shell aborted an operation.</param>
	/// <param name="isStillThere">Whether the item exists at its path after the operation.</param>
	/// <param name="recycledPath">The place of the item in the recycle bin that the shell reported, or <see langword="null"/> for none.</param>
	/// <param name="reportedDeletedWithoutLocation">Whether the shell reported the item as deleted without a place in the recycle bin.</param>
	/// <param name="locationFailure">Why the place of the item could not be read, or <see langword="null"/> for no reason.</param>
	/// <returns>The result, whose failure names the item for every outcome but <see cref="RecycleOutcome.Recycled"/>.</returns>
	internal static RecycleResult FromShellReport(
		string path,
		bool wouldDeletePermanently,
		int error,
		bool aborted,
		bool isStillThere,
		string? recycledPath,
		bool reportedDeletedWithoutLocation,
		Exception? locationFailure
	)
	{
		if (wouldDeletePermanently)
		{
			return new RecycleResult(
				RecycleOutcome.Refused,
				Failure: new IOException($"The item '{path}' cannot be moved into the recycle bin of its drive, so it was left as it is.")
			);
		}

		if (error < 0 || aborted)
		{
			return new RecycleResult(
				RecycleOutcome.Failed,
				Failure: new IOException(
					$"The item '{path}' could not be moved into the recycle bin (0x{error:X8}).",
					error < 0 ? Marshal.GetExceptionForHR(error) : null
				)
			);
		}

		if (isStillThere)
		{
			return new RecycleResult(
				RecycleOutcome.Failed,
				Failure: new IOException($"The item '{path}' is still there after it was moved into the recycle bin.")
			);
		}

		if (!string.IsNullOrEmpty(recycledPath))
			return new RecycleResult(RecycleOutcome.Recycled, recycledPath);

		if (reportedDeletedWithoutLocation)
		{
			return new RecycleResult(
				RecycleOutcome.LocationUnknown,
				Failure: new IOException(
					$"The item '{path}' left its place and the shell reported it as deleted without a place in the recycle bin, so it may have been deleted for good."
				)
			);
		}

		return new RecycleResult(
			RecycleOutcome.LocationUnknown,
			Failure: new IOException(
				$"The item '{path}' left its place, but the shell gave no readable place for it in the recycle bin, so where it is cannot be told.",
				locationFailure
			)
		);
	}
}

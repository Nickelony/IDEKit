namespace Nickelony.Toolkit.RecycleBin;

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

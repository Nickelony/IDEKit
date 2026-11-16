namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Holds the behavior choices of a <see cref="DocumentReplacementApplier"/>.</summary>
public sealed record DocumentReplacementApplierOptions
{
	/// <summary>The options that stop at the first target that is not applied.</summary>
	public static DocumentReplacementApplierOptions Default { get; } = new();

	/// <summary>
	/// Whether to continue past a rejected or unknown target and aggregate the per-target outcomes;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <see langword="true"/> matches how an LSP client applies
	/// a workspace edit. <see langword="false"/> stops at the first target that is not applied and marks the remaining
	/// targets not applied. Later targets for a document whose replacement was not applied are skipped either way,
	/// and cancellation still stops the application.
	/// </remarks>
	public bool ContinueOnFailure { get; init; }
}

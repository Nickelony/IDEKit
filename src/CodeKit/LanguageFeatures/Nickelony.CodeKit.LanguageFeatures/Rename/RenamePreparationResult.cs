namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>Classifies how a request to prepare a rename ended.</summary>
/// <remarks>
/// The enum can grow as a preparation learns another way to end, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum RenamePreparationOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The symbol at the offset can be renamed, and <see cref="RenamePreparationResult.Preparation"/> describes it.
	/// </summary>
	Renameable = 1,

	/// <summary>
	/// The provider answered that no symbol that can be renamed lies at the offset, with the message the language
	/// server gave when it gave one.
	/// </summary>
	NotRenameable = 2,

	/// <summary>
	/// The provider cannot prepare a rename for the document, so a host prompts for a name without a prefill.
	/// </summary>
	Unsupported = 3,

	/// <summary>
	/// The provider got no answer, because the language server did not start, did not answer in time or lost
	/// its connection.
	/// </summary>
	Failed = 4,

	/// <summary>The caller canceled the request.</summary>
	Canceled = 5,
}

/// <summary>Describes how a request to prepare a rename ended, and the symbol it found.</summary>
/// <remarks>
/// <para>
/// The static factories keep <see cref="Preparation"/> set exactly
/// for the outcome <see cref="RenamePreparationOutcome.Renameable"/>.
/// </para>
/// <para>
/// A host that follows the specification shows <see cref="Message"/> to the user when it is set.
/// </para>
/// </remarks>
public sealed record RenamePreparationResult
{
	private RenamePreparationResult(RenamePreparationOutcome outcome, RenamePreparation? preparation, string? message)
	{
		Outcome = outcome;
		Preparation = preparation;
		Message = message;
	}

	/// <summary>Creates the result for a symbol that can be renamed.</summary>
	/// <param name="preparation">The range of the symbol and the name to show in the prompt.</param>
	/// <returns>A result of outcome <see cref="RenamePreparationOutcome.Renameable"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="preparation"/> is <see langword="null"/>.</exception>
	public static RenamePreparationResult Renameable(RenamePreparation preparation)
	{
		ArgumentNullException.ThrowIfNull(preparation);
		return new(RenamePreparationOutcome.Renameable, preparation, message: null);
	}

	/// <summary>Creates the result for a position that holds no symbol that can be renamed.</summary>
	/// <param name="message">
	/// The explanation the language server gave, or <see langword="null"/> when it gave none.
	/// </param>
	/// <returns>A result of outcome <see cref="RenamePreparationOutcome.NotRenameable"/>.</returns>
	public static RenamePreparationResult NotRenameable(string? message = null) =>
		new(RenamePreparationOutcome.NotRenameable, preparation: null, message);

	/// <summary>Creates the result for a provider that cannot prepare a rename.</summary>
	/// <returns>A result of outcome <see cref="RenamePreparationOutcome.Unsupported"/>.</returns>
	public static RenamePreparationResult Unsupported() => new(RenamePreparationOutcome.Unsupported, preparation: null, message: null);

	/// <summary>Creates the result for a request that got no answer.</summary>
	/// <returns>A result of outcome <see cref="RenamePreparationOutcome.Failed"/>.</returns>
	public static RenamePreparationResult Failed() => new(RenamePreparationOutcome.Failed, preparation: null, message: null);

	/// <summary>Creates the result for a request that its caller canceled.</summary>
	/// <returns>A result of outcome <see cref="RenamePreparationOutcome.Canceled"/>.</returns>
	public static RenamePreparationResult Canceled() => new(RenamePreparationOutcome.Canceled, preparation: null, message: null);

	/// <summary>How the request ended.</summary>
	public RenamePreparationOutcome Outcome { get; }

	/// <summary>
	/// The range and the name of the symbol, set for the outcome <see cref="RenamePreparationOutcome.Renameable"/>.
	/// </summary>
	public RenamePreparation? Preparation { get; }

	/// <summary>
	/// The explanation the language server gave for a position that cannot be renamed,
	/// or <see langword="null"/> when none.
	/// </summary>
	public string? Message { get; }
}

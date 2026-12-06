using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>Describes how a request for the edits of a rename ended, and the edit it produced.</summary>
/// <remarks>
/// <para>
/// The static factories keep <see cref="Edit"/> set exactly for the outcome <see cref="RenameOutcome.Edited"/>,
/// and <see cref="Message"/> set only for the outcome <see cref="RenameOutcome.Rejected"/>.
/// </para>
/// <para>
/// A host that follows the specification shows <see cref="Message"/> to the user when it is set, as it does for
/// the message of a <see cref="RenamePreparationResult"/>. A provider returns a file operation as a
/// <see cref="ResourceOperation"/> step of <see cref="WorkspaceEdit.Changes"/> only to a host that opted in.
/// </para>
/// </remarks>
public sealed record RenameResult
{
	private RenameResult(RenameOutcome outcome, WorkspaceEdit? edit, string? message)
	{
		Outcome = outcome;
		Edit = edit;
		Message = message;
	}

	/// <summary>Creates the result for a rename that produced edits.</summary>
	/// <param name="edit">The workspace edit that renames the symbol.</param>
	/// <returns>A result of outcome <see cref="RenameOutcome.Edited"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="edit"/> is <see langword="null"/>.</exception>
	public static RenameResult Edited(WorkspaceEdit edit)
	{
		ArgumentNullException.ThrowIfNull(edit);
		return new(RenameOutcome.Edited, edit, message: null);
	}

	/// <summary>Creates the result for a rename that changes nothing, or whose edit the provider could not use.</summary>
	/// <returns>A result of outcome <see cref="RenameOutcome.NothingToChange"/>.</returns>
	public static RenameResult NothingToChange() => new(RenameOutcome.NothingToChange, edit: null, message: null);

	/// <summary>Creates the result for a request that the provider or its language server refused.</summary>
	/// <param name="message">
	/// The explanation the language server gave, or <see langword="null"/> when it gave none, as for a blank name.
	/// </param>
	/// <returns>A result of outcome <see cref="RenameOutcome.Rejected"/>.</returns>
	public static RenameResult Rejected(string? message = null) => new(RenameOutcome.Rejected, edit: null, message);

	/// <summary>Creates the result for a provider that cannot rename in the document.</summary>
	/// <returns>A result of outcome <see cref="RenameOutcome.Unsupported"/>.</returns>
	public static RenameResult Unsupported() => new(RenameOutcome.Unsupported, edit: null, message: null);

	/// <summary>Creates the result for a request that got no answer.</summary>
	/// <returns>A result of outcome <see cref="RenameOutcome.Failed"/>.</returns>
	public static RenameResult Failed() => new(RenameOutcome.Failed, edit: null, message: null);

	/// <summary>Creates the result for a request that its caller canceled.</summary>
	/// <returns>A result of outcome <see cref="RenameOutcome.Canceled"/>.</returns>
	public static RenameResult Canceled() => new(RenameOutcome.Canceled, edit: null, message: null);

	/// <summary>Creates the result for an edit that the provider held back for its file operations.</summary>
	/// <returns>A result of outcome <see cref="RenameOutcome.FileOperationsWithheld"/>.</returns>
	public static RenameResult FileOperationsWithheld() => new(RenameOutcome.FileOperationsWithheld, edit: null, message: null);

	/// <summary>How the request ended.</summary>
	public RenameOutcome Outcome { get; }

	/// <summary>The workspace edit that renames the symbol, set for the outcome <see cref="RenameOutcome.Edited"/>.</summary>
	public WorkspaceEdit? Edit { get; }

	/// <summary>
	/// The explanation the language server gave for a rejected rename, or <see langword="null"/> when it gave none or
	/// the outcome is another.
	/// </summary>
	public string? Message { get; }
}

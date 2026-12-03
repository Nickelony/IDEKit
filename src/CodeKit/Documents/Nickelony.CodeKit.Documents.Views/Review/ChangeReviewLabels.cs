using Nickelony.Toolkit.Localization;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>The texts of a change review panel, which a host replaces to translate them.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no composite format
/// or that names an argument past the ones its call supplies. A text that holds a count is a
/// <see cref="PluralText"/>, whose forms are checked the same way. A caption may mark an access key with an underscore.
/// </remarks>
public sealed record ChangeReviewLabels
{
	private string _automationName = "Change review";
	private string _acceptAllCaption = "_Accept all";
	private string _rejectAllCaption = "_Reject all";
	private string _undoAcceptedCaption = "_Undo accepted";
	private string _undoRejectedCaption = "_Undo rejected";
	private string _previousChangeCaption = "_Previous change";
	private string _nextChangeCaption = "_Next change";
	private string _noChangeStatus = "No change is left to review.";
	private PluralText _pendingChangesFormat = new("en", "{0} changes to review") { One = "{0} change to review" };
	private PluralText _pendingFilesFormat = new("en", "in {0} files") { One = "in {0} file" };
	private string _pendingSummaryFormat = "{0} {1}.";
	private string _rebasedStatusFormat = "A file changed, so the review was recomputed. {0}";
	private string _blockedStatusFormat = "A file has edits that are not published yet, so nothing changed. {0}";
	private string _failedStatusFormat = "The store refused the change. {0}";
	private string _documentClosedStatusFormat = "A file was closed, so it left the review. {0}";
	private string _hunkNotFoundStatusFormat = "That change was already settled. {0}";
	private string _errorStatusFormat = "The review failed: {0}";

	/// <summary>The English texts.</summary>
	public static ChangeReviewLabels Default { get; } = new();

	/// <summary>
	/// The name that assistive technology reads for the panel when the host set none; defaults to <c>Change review</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AutomationName
	{
		get => _automationName;
		init => _automationName = value ?? throw new ArgumentNullException(nameof(AutomationName));
	}

	/// <summary>The caption of the button that accepts every pending hunk; defaults to <c>_Accept all</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AcceptAllCaption
	{
		get => _acceptAllCaption;
		init => _acceptAllCaption = value ?? throw new ArgumentNullException(nameof(AcceptAllCaption));
	}

	/// <summary>The caption of the button that rejects every pending hunk; defaults to <c>_Reject all</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RejectAllCaption
	{
		get => _rejectAllCaption;
		init => _rejectAllCaption = value ?? throw new ArgumentNullException(nameof(RejectAllCaption));
	}

	/// <summary>
	/// The caption of the restore button while no reviewed document is applied; defaults to <c>_Undo accepted</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UndoAcceptedCaption
	{
		get => _undoAcceptedCaption;
		init => _undoAcceptedCaption = value ?? throw new ArgumentNullException(nameof(UndoAcceptedCaption));
	}

	/// <summary>
	/// The caption of the restore button while a reviewed document is applied; defaults to <c>_Undo rejected</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UndoRejectedCaption
	{
		get => _undoRejectedCaption;
		init => _undoRejectedCaption = value ?? throw new ArgumentNullException(nameof(UndoRejectedCaption));
	}

	/// <summary>
	/// The caption of the button that moves to the previous change; defaults to <c>_Previous change</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousChangeCaption
	{
		get => _previousChangeCaption;
		init => _previousChangeCaption = value ?? throw new ArgumentNullException(nameof(PreviousChangeCaption));
	}

	/// <summary>The caption of the button that moves to the next change; defaults to <c>_Next change</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextChangeCaption
	{
		get => _nextChangeCaption;
		init => _nextChangeCaption = value ?? throw new ArgumentNullException(nameof(NextChangeCaption));
	}

	/// <summary>
	/// The status sentence of a review with no pending change; defaults to <c>No change is left to review.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NoChangeStatus
	{
		get => _noChangeStatus;
		init => _noChangeStatus = value ?? throw new ArgumentNullException(nameof(NoChangeStatus));
	}

	/// <summary>
	/// The plural forms of the part of the status sentence that counts the pending changes; defaults to <c>{0} changes
	/// to review</c>, and <c>{0} change to review</c> for one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the number of pending hunks, which picks the form.</remarks>
	public PluralText PendingChangesFormat
	{
		get => _pendingChangesFormat;
		init => _pendingChangesFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(PendingChangesFormat)), nameof(PendingChangesFormat), 1);
	}

	/// <summary>
	/// The plural forms of the part of the status sentence that counts the files with a pending change; defaults to
	/// <c>in {0} files</c>, and <c>in {0} file</c> for one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the number of files that still have a pending change, which picks the form.</remarks>
	public PluralText PendingFilesFormat
	{
		get => _pendingFilesFormat;
		init => _pendingFilesFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(PendingFilesFormat)), nameof(PendingFilesFormat), 1);
	}

	/// <summary>
	/// The composite format of the status sentence of a review with pending changes; defaults to <c>{0} {1}.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the text of <see cref="PendingChangesFormat"/>, and <c>{1}</c> is the text of
	/// <see cref="PendingFilesFormat"/>, so a language words each count in its own plural form.
	/// </remarks>
	public string PendingSummaryFormat
	{
		get => _pendingSummaryFormat;
		init => _pendingSummaryFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(PendingSummaryFormat)), nameof(PendingSummaryFormat), 2);
	}

	/// <summary>
	/// The composite format of the status after a changed file made the session diff the review again; defaults to <c>A
	/// file changed, so the review was recomputed. {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the sentence of the review itself, which is <see cref="NoChangeStatus"/> or the formatted <see
	/// cref="PendingSummaryFormat"/>.
	/// </remarks>
	public string RebasedStatusFormat
	{
		get => _rebasedStatusFormat;
		init => _rebasedStatusFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(RebasedStatusFormat)), nameof(RebasedStatusFormat), 1);
	}

	/// <summary>
	/// The composite format of the status after an action that unpublished edits blocked; defaults to <c>A file has edits
	/// that are not published yet, so nothing changed. {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string BlockedStatusFormat
	{
		get => _blockedStatusFormat;
		init => _blockedStatusFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(BlockedStatusFormat)), nameof(BlockedStatusFormat), 1);
	}

	/// <summary>
	/// The composite format of the status after the document store refused an action; defaults to <c>The store refused the
	/// change. {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string FailedStatusFormat
	{
		get => _failedStatusFormat;
		init => _failedStatusFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FailedStatusFormat)), nameof(FailedStatusFormat), 1);
	}

	/// <summary>
	/// The composite format of the status after a reviewed document closed; defaults to <c>A file was closed, so it left
	/// the review. {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string DocumentClosedStatusFormat
	{
		get => _documentClosedStatusFormat;
		init => _documentClosedStatusFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(DocumentClosedStatusFormat)), nameof(DocumentClosedStatusFormat), 1);
	}

	/// <summary>
	/// The composite format of the status after a click on a hunk that the session had settled; defaults to <c>That change
	/// was already settled. {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string HunkNotFoundStatusFormat
	{
		get => _hunkNotFoundStatusFormat;
		init => _hunkNotFoundStatusFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(HunkNotFoundStatusFormat)), nameof(HunkNotFoundStatusFormat), 1);
	}

	/// <summary>
	/// The composite format of the status after an action threw; defaults to <c>The review failed: {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the message of the exception.</remarks>
	public string ErrorStatusFormat
	{
		get => _errorStatusFormat;
		init => _errorStatusFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(ErrorStatusFormat)), nameof(ErrorStatusFormat), 1);
	}
}

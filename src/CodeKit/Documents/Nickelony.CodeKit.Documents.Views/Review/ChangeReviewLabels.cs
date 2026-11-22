using System.Globalization;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>The texts of a change review panel, which a host replaces to translate them.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no format. A caption
/// may mark an access key with an underscore.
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
	private string _pendingStatusFormat = "{0} change(s) to review in {1} file(s).";
	private string _rebasedStatusFormat = "A file changed, so the review was recomputed. {0}";
	private string _blockedStatusFormat = "A file has edits that are not published yet, so nothing changed. {0}";
	private string _failedStatusFormat = "The store refused the change. {0}";
	private string _documentClosedStatusFormat = "A file was closed, so it left the review. {0}";
	private string _unknownHunkStatusFormat = "That change was already settled. {0}";
	private string _failureFormat = "The review failed: {0}";

	/// <summary>The English texts.</summary>
	public static ChangeReviewLabels Default { get; } = new();

	/// <summary>
	/// The name that assistive technology reads for the panel when the host set none; the default is "Change review".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AutomationName
	{
		get => _automationName;
		init => _automationName = value ?? throw new ArgumentNullException(nameof(AutomationName));
	}

	/// <summary>The caption of the button that accepts every pending hunk; the default is "_Accept all".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AcceptAllCaption
	{
		get => _acceptAllCaption;
		init => _acceptAllCaption = value ?? throw new ArgumentNullException(nameof(AcceptAllCaption));
	}

	/// <summary>The caption of the button that rejects every pending hunk; the default is "_Reject all".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RejectAllCaption
	{
		get => _rejectAllCaption;
		init => _rejectAllCaption = value ?? throw new ArgumentNullException(nameof(RejectAllCaption));
	}

	/// <summary>
	/// The caption of the restore button while no reviewed document is applied; the default is "_Undo accepted".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UndoAcceptedCaption
	{
		get => _undoAcceptedCaption;
		init => _undoAcceptedCaption = value ?? throw new ArgumentNullException(nameof(UndoAcceptedCaption));
	}

	/// <summary>
	/// The caption of the restore button while a reviewed document is applied; the default is "_Undo rejected".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UndoRejectedCaption
	{
		get => _undoRejectedCaption;
		init => _undoRejectedCaption = value ?? throw new ArgumentNullException(nameof(UndoRejectedCaption));
	}

	/// <summary>The caption of the button that moves to the previous change; the default is "_Previous change".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousChangeCaption
	{
		get => _previousChangeCaption;
		init => _previousChangeCaption = value ?? throw new ArgumentNullException(nameof(PreviousChangeCaption));
	}

	/// <summary>The caption of the button that moves to the next change; the default is "_Next change".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextChangeCaption
	{
		get => _nextChangeCaption;
		init => _nextChangeCaption = value ?? throw new ArgumentNullException(nameof(NextChangeCaption));
	}

	/// <summary>
	/// The status sentence of a review with no pending change; the default is "No change is left to review.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NoChangeStatus
	{
		get => _noChangeStatus;
		init => _noChangeStatus = value ?? throw new ArgumentNullException(nameof(NoChangeStatus));
	}

	/// <summary>
	/// The composite format of the status sentence of a review with pending changes; the default is "{0} change(s) to
	/// review in {1} file(s).".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the number of pending hunks, and <c>{1}</c> is the number of files that still have one.
	/// </remarks>
	public string PendingStatusFormat
	{
		get => _pendingStatusFormat;
		init => _pendingStatusFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(PendingStatusFormat)), nameof(PendingStatusFormat));
	}

	/// <summary>
	/// The composite format of the status after a changed file made the session diff the review again; the default is "A
	/// file changed, so the review was recomputed. {0}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the sentence of the review itself, which is <see cref="NoChangeStatus"/> or the formatted <see
	/// cref="PendingStatusFormat"/>.
	/// </remarks>
	public string RebasedStatusFormat
	{
		get => _rebasedStatusFormat;
		init => _rebasedStatusFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(RebasedStatusFormat)), nameof(RebasedStatusFormat));
	}

	/// <summary>
	/// The composite format of the status after an action that unpublished edits blocked; the default is "A file has edits
	/// that are not published yet, so nothing changed. {0}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string BlockedStatusFormat
	{
		get => _blockedStatusFormat;
		init => _blockedStatusFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(BlockedStatusFormat)), nameof(BlockedStatusFormat));
	}

	/// <summary>
	/// The composite format of the status after the document store refused an action; the default is "The store refused
	/// the change. {0}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string FailedStatusFormat
	{
		get => _failedStatusFormat;
		init => _failedStatusFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FailedStatusFormat)), nameof(FailedStatusFormat));
	}

	/// <summary>
	/// The composite format of the status after a reviewed document closed; the default is "A file was closed, so it left
	/// the review. {0}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string DocumentClosedStatusFormat
	{
		get => _documentClosedStatusFormat;
		init => _documentClosedStatusFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(DocumentClosedStatusFormat)), nameof(DocumentClosedStatusFormat));
	}

	/// <summary>
	/// The composite format of the status after a click on a hunk that the session had settled; the default is "That
	/// change was already settled. {0}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the sentence of the review itself, as for <see cref="RebasedStatusFormat"/>.</remarks>
	public string UnknownHunkStatusFormat
	{
		get => _unknownHunkStatusFormat;
		init => _unknownHunkStatusFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(UnknownHunkStatusFormat)), nameof(UnknownHunkStatusFormat));
	}

	/// <summary>
	/// The composite format of the status after an action threw; the default is "The review failed: {0}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the message of the exception.</remarks>
	public string FailureFormat
	{
		get => _failureFormat;
		init => _failureFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FailureFormat)), nameof(FailureFormat));
	}

	private static string RequireFormat(string value, string propertyName)
	{
		try
		{
			_ = string.Format(CultureInfo.InvariantCulture, value, 0L, 0L, 0L);
		}
		catch (FormatException exception)
		{
			throw new ArgumentException("The text is no composite format string.", propertyName, exception);
		}

		return value;
	}
}

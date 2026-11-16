namespace Nickelony.Toolkit.Settings;

/// <summary>
/// A document read from parsed JSON with the properties it passed over, or the reason it could not be read.
/// </summary>
/// <param name="Document">The document, or <see langword="null"/> when the JSON could not be read as one.</param>
/// <param name="Issues">The properties that took their default.</param>
/// <param name="RejectionReason">Why the JSON was rejected; otherwise, <see langword="null"/>.</param>
/// <param name="Exception">The exception behind the rejection, or <see langword="null"/> when there was none.</param>
internal sealed record JsonDocumentDecodeResult<T>(
	T? Document,
	IReadOnlyList<JsonDocumentPropertyIssue> Issues,
	string? RejectionReason,
	Exception? Exception
)
	where T : class
{
	internal static JsonDocumentDecodeResult<T> Rejected(string reason, Exception? exception) =>
		new(Document: null, Issues: [], RejectionReason: reason, exception);
}

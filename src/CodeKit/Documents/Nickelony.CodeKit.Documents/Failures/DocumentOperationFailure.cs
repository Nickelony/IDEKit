using System.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Failures;

/// <summary>Describes a failure returned by a document operation.</summary>
/// <param name="Code">A stable category for the failure.</param>
/// <param name="Message">A human-readable failure message.</param>
/// <param name="Exception">The underlying exception when one was available; otherwise, <see langword="null"/>.</param>
/// <remarks>
/// Use <see cref="Message"/> for display or logging rather than depending on <see cref="Exception"/> being present.
/// </remarks>
public sealed record DocumentOperationFailure(string Code, string Message, Exception? Exception = null)
{
	/// <summary>
	/// Creates the failure that the library reports for an exception, so a host classifies one the same way.
	/// </summary>
	/// <param name="exception">The exception that ended the operation.</param>
	/// <param name="fallbackCode">
	/// The code that names the operation, for an exception that has no code of its own.
	/// </param>
	/// <returns>
	/// A failure that keeps <paramref name="exception"/> and its message, with the code
	/// <see cref="DocumentOperationFailureCodes.AccessDenied"/> for an <see cref="UnauthorizedAccessException"/>,
	/// <see cref="DocumentOperationFailureCodes.InvalidEncoding"/> for a decode or an encode failure,
	/// <see cref="DocumentOperationFailureCodes.EncodingUnavailable"/> for an encoding that the process cannot
	/// resolve, and <paramref name="fallbackCode"/> for any other exception.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="exception"/> or <paramref name="fallbackCode"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The store reports every failure of a read, a write, a move and a delete through this rule, so a file system or
	/// a host that wraps one reports the same code for the same cause. A permission failure is a property of the path,
	/// not of the operation, so it reads as <see cref="DocumentOperationFailureCodes.AccessDenied"/> whichever
	/// operation hit it; a decode failure is an encoding problem, so an open, a reload, a conflict resolution and a
	/// save agree on it.
	/// </remarks>
	public static DocumentOperationFailure FromException(Exception exception, string fallbackCode)
	{
		ArgumentNullException.ThrowIfNull(exception);
		ArgumentNullException.ThrowIfNull(fallbackCode);

		string code = exception switch
		{
			DecoderFallbackException or EncoderFallbackException => DocumentOperationFailureCodes.InvalidEncoding,
			EncodingUnavailableException => DocumentOperationFailureCodes.EncodingUnavailable,
			UnauthorizedAccessException => DocumentOperationFailureCodes.AccessDenied,
			_ => fallbackCode,
		};

		return new DocumentOperationFailure(code, exception.Message, exception);
	}
}

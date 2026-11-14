namespace Nickelony.CodeKit.Documents.Failures;

/// <summary>Describes a failure returned by a document operation.</summary>
/// <param name="Code">A stable category for the failure.</param>
/// <param name="Message">A human-readable failure message.</param>
/// <param name="Exception">The underlying exception when one was available; otherwise, <see langword="null"/>.</param>
/// <remarks>
/// Use <see cref="Message"/> for display or logging rather than depending on <see cref="Exception"/> being present.
/// </remarks>
public sealed record DocumentOperationFailure(string Code, string Message, Exception? Exception = null);

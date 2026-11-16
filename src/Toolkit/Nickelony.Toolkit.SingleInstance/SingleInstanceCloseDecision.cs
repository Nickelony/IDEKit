namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// What an application answers to a request to close: it agrees and exits, or it refuses with a reason.
/// </summary>
/// <remarks>
/// <para>
/// An application answers after it saved its work or asked its user. A decision to close carries the action
/// that ends the application, which the gate runs once the answer has left, so the requester reads the answer
/// before the process ends.
/// </para>
/// <para>
/// The gate answers a refusal itself when the handler throws, with the exception message as the reason,
/// because an application that cannot say whether it is safe to end must not be ended.
/// </para>
/// </remarks>
public sealed class SingleInstanceCloseDecision
{
	private SingleInstanceCloseDecision(bool agreed, string? reason, Action? exit)
	{
		Agreed = agreed;
		Reason = reason;
		Exit = exit;
	}

	/// <summary>Whether the application agreed to close.</summary>
	public bool Agreed { get; }

	/// <summary>Why the application refused, or <see langword="null"/> when it agreed or gave no reason.</summary>
	public string? Reason { get; }

	internal Action? Exit { get; }

	/// <summary>Agrees to close.</summary>
	/// <param name="exit">
	/// Ends the application, such as the shutdown of its UI. The gate runs it once, after it sent the answer,
	/// on the dispatcher thread when there is a dispatcher and on a thread-pool thread otherwise.
	/// </param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exit"/> is <see langword="null"/>.</exception>
	public static SingleInstanceCloseDecision Agree(Action exit)
	{
		ArgumentNullException.ThrowIfNull(exit);
		return new SingleInstanceCloseDecision(agreed: true, reason: null, exit);
	}

	/// <summary>Refuses to close.</summary>
	/// <param name="reason">
	/// Why the application stays open,
	/// such as the document with unsaved work, or <see langword="null"/> for none. The text is cut to the length limit
	/// of <see cref="SingleInstanceCloseRequest.Reason"/>.
	/// </param>
	/// <returns>The decision.</returns>
	public static SingleInstanceCloseDecision Refuse(string? reason = null) => new(agreed: false, reason, exit: null);
}

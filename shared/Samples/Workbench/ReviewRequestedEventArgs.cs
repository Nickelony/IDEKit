using Nickelony.CodeKit.Documents.Views.Review;

namespace Nickelony.Samples;

/// <summary>Carries a review that a command asks the window to show.</summary>
/// <param name="session">The review, which the window shows and the workbench disposes.</param>
/// <param name="title">The title of the review window.</param>
/// <param name="closed">Completes when the window is closed.</param>
internal sealed class ReviewRequestedEventArgs(ChangeReviewSession session, string title, TaskCompletionSource closed) : EventArgs
{
	internal ChangeReviewSession Session { get; } = session;

	internal string Title { get; } = title;

	/// <summary>Tells the command that proposed the change that the person closed the review.</summary>
	internal void NotifyClosed() => closed.TrySetResult();
}

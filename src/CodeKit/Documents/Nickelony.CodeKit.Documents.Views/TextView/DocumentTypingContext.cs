using System.Runtime.CompilerServices;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Who typed a text and in which undo group, noted as it was typed, because a text that a view holds back reaches the
/// history in the flow of whoever publishes it.
/// </summary>
/// <remarks>
/// The coordinator notes the context of the text that a publication put into the store, and it hands that text to the other
/// views inside <see cref="FollowAsync"/>. The recorder of such a view then reads <see cref="Current"/>.
/// </remarks>
/// <param name="Flow">The flow of the edit, which the change is recorded in.</param>
/// <param name="Author">Who typed, or <see langword="null"/> for the author that has no name.</param>
/// <param name="Group">The undo group that was open, or <see langword="null"/> outside a group.</param>
internal sealed record DocumentTypingContext(CallbackContext Flow, string? Author, UndoGroup? Group)
{
	private static readonly AsyncLocal<FollowState?> s_current = new();
	private static readonly ConditionalWeakTable<IDocumentView, DocumentTypingContext> s_lastOfView = [];

	/// <summary>
	/// Whose text the view of the calling flow takes over, or <see langword="null"/> when no typing made the text.
	/// </summary>
	internal static DocumentTypingContext? Current => s_current.Value?.Typing;

	// The flow without the marks of the calls that are in flight, which the flow of the edit takes over from whoever runs in it.
	private ExecutionContext? OwnFlow { get; } = ExecutionContext.Capture();

	/// <summary>Records in the flow of the edit.</summary>
	/// <param name="record">Records the change.</param>
	/// <param name="isOutsideRun">
	/// Whether an undo that is in flight publishes the typing, so the change has to be recorded as one that is no part
	/// of that undo.
	/// </param>
	internal void Run(Action record, bool isOutsideRun)
	{
		if (isOutsideRun && OwnFlow is { } flow)
			ExecutionContext.Run(flow, _ => record(), state: null);
		else
			Flow.Run(record);
	}

	/// <summary>Whether a text of the other context belongs to the same step as one of this context.</summary>
	internal bool IsOneStepWith(DocumentTypingContext other) =>
		string.Equals(Author, other.Author, StringComparison.Ordinal) && ReferenceEquals(Group, other.Group);

	/// <summary>Notes the last typing in a view that does not tell with its publication whose text it is.</summary>
	internal static void NoteLast(IDocumentView view, DocumentTypingContext typing) => s_lastOfView.AddOrUpdate(view, typing);

	/// <summary>Finds the last typing that <see cref="NoteLast"/> noted for a view.</summary>
	internal static DocumentTypingContext? FindLast(IDocumentView view) =>
		s_lastOfView.TryGetValue(view, out DocumentTypingContext? typing) ? typing : null;

	/// <summary>Calls a view that takes a text over, with <see cref="Current"/> set to whose typing the text holds.</summary>
	/// <remarks>
	/// Work that a handler of the host starts meanwhile keeps the flow of the call, so <see cref="Current"/> is
	/// <see langword="null"/> in it once the call ended.
	/// </remarks>
	internal static async ValueTask<TResult> FollowAsync<TResult>(DocumentTypingContext? typing, Func<ValueTask<TResult>> callAsync)
	{
		var state = new FollowState { Typing = typing };
		s_current.Value = state;

		try
		{
			return await callAsync().ConfigureAwait(false);
		}
		finally
		{
			state.Typing = null;
		}
	}

	private sealed class FollowState
	{
		internal DocumentTypingContext? Typing { get; set; }
	}
}

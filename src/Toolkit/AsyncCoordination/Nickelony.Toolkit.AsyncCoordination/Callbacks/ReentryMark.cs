namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>
/// A mark on the asynchronous flow that says which operation a call stands in, so the owner of the operation can refuse a
/// call that would wait for itself.
/// </summary>
/// <typeparam name="TOperation">What stands for one operation.</typeparam>
/// <remarks>
/// <para>
/// The mark flows as the value of an <see cref="AsyncLocal{T}"/> does: it reaches everything that the operation starts and
/// stays in the flow that sets it.
/// </para>
/// <para>
/// A <see cref="CallbackContext"/> takes it along, which it does with no <see cref="AsyncLocal{T}"/>. A callback runs apart
/// from the values of the flow that caused it, but the operation still waits for the callback.
/// </para>
/// </remarks>
public sealed class ReentryMark<TOperation>
	where TOperation : class
{
	/// <summary>
	/// The operation that the calling flow stands in, which can have ended by now, or <see langword="null"/> for none.
	/// </summary>
	public TOperation? Value
	{
		get => (TOperation?)ReentryMarkSet.OfFlow().Find(this);
		set => ReentryMarkSet.OfFlow().With(this, value).PutOnFlow();
	}
}

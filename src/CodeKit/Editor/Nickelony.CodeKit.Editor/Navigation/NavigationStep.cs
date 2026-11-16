namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>
/// One navigation that a <see cref="NavigationHistory"/> waits for the host to carry out, which changes the history
/// only once it is completed.
/// </summary>
/// <remarks>
/// <para>
/// A host begins a step, shows the place (it may open a document, which fails),
/// and calls <see cref="Complete"/> when the place is shown. A step that is disposed without a call
/// to <see cref="Complete"/> leaves the history as it was, so a document that cannot be opened loses no place and puts
/// none on the other list. While a step is pending, the history takes the places it observes as the new starting point
/// instead of as a navigation by the person, so the caret moves of the host's own navigation are never recorded.
/// </para>
/// <para>
/// The history runs one step at a time, and it runs on the thread of the editor.
/// </para>
/// </remarks>
public sealed class NavigationStep : IDisposable
{
	private readonly NavigationHistory _owner;

	private bool _isEnded;

	internal NavigationStep(
		NavigationHistory owner,
		NavigationStepKind kind,
		NavigationPlace? origin,
		NavigationPlace? target,
		IReadOnlyList<NavigationPlace> consumed
	)
	{
		_owner = owner;

		Kind = kind;
		Origin = origin;
		TargetPlace = target;
		Consumed = consumed;
	}

	/// <summary>
	/// The place that Back, Forward, the last edit or the next edit leads to, or <see langword="null"/> for a jump,
	/// which the host performs itself.
	/// </summary>
	/// <remarks>
	/// The location follows the text edited since the history
	/// took the place, so it is where the same text now is. Its document can be gone or its offsets out of range,
	/// and applying it with <see cref="NavigationLocationPlanner"/> clamps the offsets.
	/// </remarks>
	public NavigationLocation? Target => TargetPlace?.ToLocation();

	internal NavigationStepKind Kind { get; }

	/// <summary>The place the person leaves, which the step puts on the other list once it completes.</summary>
	internal NavigationPlace? Origin { get; }

	internal NavigationPlace? TargetPlace { get; }

	/// <summary>
	/// The places that completing the step takes off their list: the target and the places above it that equal
	/// the origin.
	/// </summary>
	internal IReadOnlyList<NavigationPlace> Consumed { get; }

	/// <summary>Whether the history observed a place while the step was pending.</summary>
	internal bool WasObserved { get; set; }

	/// <summary>Records the navigation in the history after the host showed the place.</summary>
	/// <exception cref="InvalidOperationException">The step was completed or disposed already.</exception>
	public void Complete()
	{
		if (_isEnded)
			throw new InvalidOperationException("The step was completed or disposed already.");

		_isEnded = true;
		_owner.CompleteStep(this);
	}

	/// <summary>
	/// Ends the step; when it was not completed, the history stays as it was and stops waiting for the host.
	/// </summary>
	public void Dispose()
	{
		if (_isEnded)
			return;

		_isEnded = true;
		_owner.AbandonStep(this);
	}
}

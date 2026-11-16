namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// The source policy of an items control: it drags the items the control found,
/// offers a move and, where the items clone, a copy.
/// </summary>
/// <remarks>
/// The policy keeps no state between two drags, so one instance serves several controls. A move out of the list
/// is completed by the target, which removes the items from the origin of the session once they arrived.
/// </remarks>
public sealed class ListDragSourcePolicy : IDragSourcePolicy
{
	private readonly ListDropOptions _options;

	/// <summary>Creates a policy.</summary>
	/// <param name="sourceKind">
	/// The host's name for the kind of items the control holds, which a target reads to decide what it accepts.
	/// </param>
	/// <param name="options">
	/// The options whose clone decides whether the items offer a copy, or <see langword="null"/> to use the defaults.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="sourceKind"/> is <see langword="null"/>.</exception>
	public ListDragSourcePolicy(string sourceKind = "items", ListDropOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(sourceKind);

		SourceKind = sourceKind;
		_options = options ?? ListDropOptions.Default;
	}

	/// <inheritdoc/>
	public string SourceKind { get; }

	/// <inheritdoc/>
	public IReadOnlyList<object> GetItems(DragSourceRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Items);

		return request.Items;
	}

	/// <inheritdoc/>
	public TransferEffects GetAllowedEffects(IReadOnlyList<object> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		return _options.CloneItem is null ? TransferEffects.Move : TransferEffects.Move | TransferEffects.Copy;
	}

	/// <inheritdoc/>
	public string? GetDragLabel(IReadOnlyList<object> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		return null;
	}

	/// <inheritdoc/>
	public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		return [];
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A list has nothing to do when a drag ends: the target changed the lists already.
	/// </remarks>
	public void HandleDragCompleted(DragSession session, TransferResult result)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(result);
	}
}

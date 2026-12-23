using System.Collections.Immutable;

namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>The marks of every owner on one flow, which move into a callback together.</summary>
internal sealed class ReentryMarkSet
{
	private static readonly ReentryMarkSet s_none = new(ImmutableDictionary.Create<object, object>(ReferenceEqualityComparer.Instance));
	private static readonly AsyncLocal<ReentryMarkSet?> s_ofFlow = new();

	private readonly ImmutableDictionary<object, object> _operations;

	private ReentryMarkSet(ImmutableDictionary<object, object> operations) => _operations = operations;

	/// <summary>The marks of the calling flow.</summary>
	internal static ReentryMarkSet OfFlow() => s_ofFlow.Value ?? s_none;

	/// <summary>Gives the calling flow these marks in place of its own.</summary>
	internal void PutOnFlow() => s_ofFlow.Value = this;

	/// <summary>Finds the operation of a mark, or <see langword="null"/> when the flow stands in none.</summary>
	internal object? Find(object mark) => _operations.GetValueOrDefault(mark);

	/// <summary>Makes the set in which a mark names an operation, or no operation.</summary>
	internal ReentryMarkSet With(object mark, object? operation) =>
		new(operation is null ? _operations.Remove(mark) : _operations.SetItem(mark, operation));
}

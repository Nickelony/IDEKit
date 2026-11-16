using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>The filters under which the server wants to hear about file operations, one list per operation.</summary>
/// <remarks>
/// An empty list means the server asked for nothing of that operation:
/// it states no filter, so no file matches. Equality compares the lists element by element in order, like the rest
/// of <see cref="NegotiatedServerCapabilities"/>.
/// </remarks>
public sealed record NegotiatedFileOperationCapabilities
{
	/// <summary>The snapshot of a server that asked for no file operation.</summary>
	public static NegotiatedFileOperationCapabilities None { get; } = new();

	/// <summary>The filters for <c>workspace/didCreateFiles</c>.</summary>
	public IReadOnlyList<FileOperationFilterPayload> DidCreate { get; init; } = [];

	/// <summary>The filters for <c>workspace/willCreateFiles</c>.</summary>
	public IReadOnlyList<FileOperationFilterPayload> WillCreate { get; init; } = [];

	/// <summary>The filters for <c>workspace/didRenameFiles</c>.</summary>
	public IReadOnlyList<FileOperationFilterPayload> DidRename { get; init; } = [];

	/// <summary>The filters for <c>workspace/willRenameFiles</c>.</summary>
	public IReadOnlyList<FileOperationFilterPayload> WillRename { get; init; } = [];

	/// <summary>The filters for <c>workspace/didDeleteFiles</c>.</summary>
	public IReadOnlyList<FileOperationFilterPayload> DidDelete { get; init; } = [];

	/// <summary>The filters for <c>workspace/willDeleteFiles</c>.</summary>
	public IReadOnlyList<FileOperationFilterPayload> WillDelete { get; init; } = [];

	/// <inheritdoc/>
	public bool Equals(NegotiatedFileOperationCapabilities? other)
	{
		return other is not null
			&& (
				ReferenceEquals(this, other)
				|| (
					DidCreate.SequenceEqual(other.DidCreate)
					&& WillCreate.SequenceEqual(other.WillCreate)
					&& DidRename.SequenceEqual(other.DidRename)
					&& WillRename.SequenceEqual(other.WillRename)
					&& DidDelete.SequenceEqual(other.DidDelete)
					&& WillDelete.SequenceEqual(other.WillDelete)
				)
			);
	}

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = new HashCode();

		foreach (IReadOnlyList<FileOperationFilterPayload> filters in new[] { DidCreate, WillCreate, DidRename, WillRename, DidDelete, WillDelete })
		{
			hash.Add(filters.Count);

			foreach (FileOperationFilterPayload filter in filters)
				hash.Add(filter);
		}

		return hash.ToHashCode();
	}
}

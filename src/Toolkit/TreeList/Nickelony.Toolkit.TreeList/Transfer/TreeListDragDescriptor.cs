using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Nickelony.Toolkit.TreeList;

/// <summary>The small text that a drag of a tree list leaves in the data of the operating system, so a drop finds its session.</summary>
/// <param name="SessionId">The id of the session of the drag.</param>
/// <param name="ProcessId">The id of the process that started the drag.</param>
/// <param name="SourceId">The id of the tree that started the drag.</param>
/// <param name="SourceKind">The host's name for the kind of items the source holds.</param>
/// <param name="Count">The number of dragged items.</param>
public sealed record TreeListDragDescriptor(Guid SessionId, int ProcessId, Guid SourceId, string SourceKind, int Count)
{
	private const string Header = "nickelony-treelist/1";

	/// <summary>The name of the data format that carries the descriptor; the adapters register it with their toolkit.</summary>
	public static string FormatName { get; } = "application/x-nickelony-treelist";

	/// <summary>Writes the descriptor as text.</summary>
	public string ToText()
	{
		return string.Create(
			CultureInfo.InvariantCulture,
			$"{Header};session={SessionId:N};process={ProcessId};source={SourceId:N};count={Count};kind={Uri.EscapeDataString(SourceKind)}"
		);
	}

	/// <summary>Reads a descriptor from text.</summary>
	/// <param name="text">The text a drag left in the data of the operating system.</param>
	/// <param name="descriptor">The descriptor when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the text is a descriptor; otherwise, <see langword="false"/>.</returns>
	public static bool TryParse(string? text, [NotNullWhen(true)] out TreeListDragDescriptor? descriptor)
	{
		descriptor = null;

		if (text is null)
			return false;

		string[] parts = text.Split(';');

		if (parts.Length != 6 || parts[0] != Header)
			return false;

		Dictionary<string, string> fields = new(StringComparer.Ordinal);

		foreach (string part in parts.Skip(1))
		{
			int equals = part.IndexOf('=', StringComparison.Ordinal);

			if (equals <= 0)
				return false;

			fields[part[..equals]] = part[(equals + 1)..];
		}

		if (
			!fields.TryGetValue("session", out string? session)
			|| !fields.TryGetValue("process", out string? process)
			|| !fields.TryGetValue("source", out string? source)
			|| !fields.TryGetValue("count", out string? count)
			|| !fields.TryGetValue("kind", out string? kind)
			|| !Guid.TryParseExact(session, "N", out Guid sessionId)
			|| !Guid.TryParseExact(source, "N", out Guid sourceId)
			|| !int.TryParse(s: process, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int processId)
			|| !int.TryParse(s: count, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int itemCount)
		)
		{
			return false;
		}

		descriptor = new TreeListDragDescriptor(sessionId, processId, sourceId, SourceKind: Uri.UnescapeDataString(kind), Count: itemCount);
		return true;
	}
}

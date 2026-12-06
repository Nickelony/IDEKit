using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// Writes the panel records as the text that <see cref="EditorDockPresenter.CapturePanels"/> returns and reads
/// them back, so a host stores the panels as a string, as it stores the panels of the AvalonDock adapter.
/// </summary>
/// <remarks>
/// The text is a JSON array of records with camelCase keys, which the attributes of <see cref="DockedPanelState"/> name.
/// A key is read in any case, and the former key <c>size</c> of a share is still read.
/// </remarks>
internal static class DockedPanelStateText
{
	internal static string Write(IReadOnlyList<DockedPanelState> states)
		=> JsonSerializer.Serialize(states, DockedPanelStateSerialization.Default.IReadOnlyListDockedPanelState);

	/// <exception cref="ArgumentException">The text is not an array of panel records.</exception>
	internal static IReadOnlyList<DockedPanelState> Read(string text)
	{
		try
		{
			IReadOnlyList<DockedPanelState>? states = JsonSerializer.Deserialize(
				text,
				DockedPanelStateSerialization.Default.IReadOnlyListDockedPanelState
			);

			return states is null
				? throw new ArgumentException("The text of the panels holds no list of panels.", nameof(text))
				: [.. states.Where(static state => state is not null)];
		}
		catch (JsonException exception)
		{
			throw new ArgumentException("The text of the panels is not a list of panel records.", nameof(text), exception);
		}
	}
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(IReadOnlyList<DockedPanelState>))]
internal sealed partial class DockedPanelStateSerialization : JsonSerializerContext;

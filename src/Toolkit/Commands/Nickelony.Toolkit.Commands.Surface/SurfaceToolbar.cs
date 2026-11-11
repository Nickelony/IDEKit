namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>A toolbar: a name over a list of commands and separators.</summary>
public sealed class SurfaceToolbar
{
	internal SurfaceToolbar(string name, IReadOnlyList<SurfaceEntry> entries)
	{
		Name = name;
		Entries = entries;
	}

	/// <summary>The name the placements of the commands give the toolbar.</summary>
	public string Name { get; }

	/// <summary>The commands and separators of the toolbar, in the order the catalog names them.</summary>
	public IReadOnlyList<SurfaceEntry> Entries { get; }
}

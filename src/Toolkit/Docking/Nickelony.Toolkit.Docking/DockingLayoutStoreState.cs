using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.Docking;

/// <summary>
/// What a <see cref="DockingLayoutStore"/> holds, as plain records that a host saves with its own serializer.
/// </summary>
public sealed record DockingLayoutStoreState
{
	/// <summary>
	/// The version of the form that <see cref="DockingLayoutStore.Capture"/> writes, and the one that a host compares
	/// <see cref="Version"/> with before it trusts the rest of a file it read.
	/// </summary>
	/// <remarks>
	/// A property and not a constant, so a host that reads it does not compile a version into its own assembly. The
	/// <see cref="DockingLayoutStore"/> constructor reads no version, and the editor area of each layout has the
	/// version of its own, <see cref="Nickelony.Toolkit.EditorGroups.EditorLayoutState.CurrentVersion"/>.
	/// </remarks>
	public static int CurrentVersion => 1;

	/// <summary>
	/// The version of the form, which a host that reads an older file checks against <see cref="CurrentVersion"/>
	/// before it trusts the rest.
	/// </summary>
	public int Version { get; init; } = CurrentVersion;

	/// <summary>The saved layouts, in the order they were first saved.</summary>
	public IReadOnlyList<DockingNamedLayout> Layouts { get; init; } = [];

	/// <summary>
	/// What the host last saved for the default layout, or <see langword="null"/> when it saved none.
	/// </summary>
	public DockingNamedLayout? DefaultLayout { get; init; }

	/// <summary>
	/// The former name of <see cref="DefaultLayout"/>, which a file saved before the rename still holds;
	/// <see cref="DockingLayoutStore"/> reads it whenever it is present.
	/// A save never writes it.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public DockingNamedLayout? Default { get; init; }

	/// <summary>
	/// The name of the layout that is in force, or <see langword="null"/> while the default layout is.
	/// </summary>
	public string? ActiveName { get; init; }
}

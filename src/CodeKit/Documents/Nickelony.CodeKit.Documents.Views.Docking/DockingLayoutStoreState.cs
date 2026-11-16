namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>
/// What a <see cref="DockingLayoutStore"/> holds, as plain records that a host saves with its own serializer.
/// </summary>
public sealed record DockingLayoutStoreState
{
	/// <summary>
	/// The version of the form, which a host that reads an older file checks before it trusts the rest.
	/// </summary>
	public int Version { get; init; } = 1;

	/// <summary>The saved layouts, in the order they were first saved.</summary>
	public IReadOnlyList<DockingNamedLayout> Layouts { get; init; } = [];

	/// <summary>
	/// What the host last saved for the default layout, or <see langword="null"/> when it saved none.
	/// </summary>
	public DockingNamedLayout? Default { get; init; }

	/// <summary>
	/// The name of the layout that is in force, or <see langword="null"/> while the default layout is.
	/// </summary>
	public string? ActiveName { get; init; }
}

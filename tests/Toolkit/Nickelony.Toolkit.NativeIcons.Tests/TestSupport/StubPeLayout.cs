namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Chooses the optional parts of a built PE image.</summary>
internal sealed class StubPeLayout
{
	/// <summary>
	/// The virtual address of a .reloc section after the resources, or 0 for an image whose last section holds
	/// the resources.
	/// </summary>
	internal int RelocVirtualAddress { get; init; }

	/// <summary>Whether the optional header stores the checksum.</summary>
	internal bool Checksum { get; init; }

	/// <summary>Bytes appended after the last section, which the security directory points at.</summary>
	internal byte[]? Overlay { get; init; }
}

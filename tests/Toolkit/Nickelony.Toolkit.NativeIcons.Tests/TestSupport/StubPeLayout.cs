namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Chooses the optional parts of a built PE image.</summary>
internal sealed class StubPeLayout
{
	/// <summary>The value of <see cref="RelocVirtualAddress"/> that puts the .reloc section right behind the resources.</summary>
	internal const int DirectlyAfterResources = -1;

	/// <summary>
	/// The virtual address of a .reloc section after the resources, <see cref="DirectlyAfterResources"/>, or 0 for an
	/// image whose last section holds the resources.
	/// </summary>
	internal int RelocVirtualAddress { get; init; }

	/// <summary>
	/// Whether the .reloc section holds a base relocation block that the base relocation directory names. Otherwise,
	/// the section holds the debug directory and no relocation.
	/// </summary>
	internal bool BaseRelocations { get; init; }

	/// <summary>Whether the image is a PE32 image and not a PE32+ image.</summary>
	internal bool Pe32 { get; init; }

	/// <summary>Whether the section table ends where the first section's data begins, with no free slot.</summary>
	internal bool FullHeaders { get; init; }

	/// <summary>
	/// Whether the sections are aligned to 0x200 in the file and in memory, so that the address of each equals its
	/// file offset. The headers are full.
	/// </summary>
	internal bool Flat { get; init; }

	/// <summary>The virtual address of the .text section, which the other sections follow by their own addresses.</summary>
	internal int FirstSectionAddress { get; init; } = 0x1000;

	/// <summary>Whether the optional header stores the checksum.</summary>
	internal bool Checksum { get; init; }

	/// <summary>Bytes appended after the last section, which the pointer to the COFF symbol table points at.</summary>
	internal byte[]? Overlay { get; init; }

	/// <summary>
	/// Bytes appended after the overlay that no header points at, as an installer appends its payload and finds it by its file
	/// offset.
	/// </summary>
	internal byte[]? Payload { get; init; }

	/// <summary>An Authenticode certificate table appended after the payload, which the security directory names.</summary>
	internal byte[]? Certificate { get; init; }
}

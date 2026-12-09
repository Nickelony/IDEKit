namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Where the resource tree lies: the bytes of its section in the file, and the place of the tree in them.
/// </summary>
/// <param name="Start">The offset in the file of the first byte of the section data.</param>
/// <param name="Length">The number of bytes of the section data that the file holds.</param>
/// <param name="Rva">The relative virtual address of the first byte of the section.</param>
/// <param name="TreeOffset">The offset of the root directory in the section data.</param>
internal readonly record struct ResourceSectionRange(int Start, int Length, uint Rva, int TreeOffset);

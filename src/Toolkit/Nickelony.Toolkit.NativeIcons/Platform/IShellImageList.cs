using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// The Windows <c>IImageList</c> interface, declared as far as <c>GetIcon</c>, which is the last method
/// the lookup calls.
/// </summary>
/// <remarks>
/// A COM interface is called through its method table, so the methods before <c>GetIcon</c> are declared in the order
/// of the Windows header with parameter types that fit their size and are never called.
/// </remarks>
[SupportedOSPlatform("windows")]
[ComImport]
[Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellImageList
{
	[PreserveSig]
	int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);

	[PreserveSig]
	int ReplaceIcon(int i, IntPtr hicon, ref int pi);

	[PreserveSig]
	int SetOverlayImage(int iImage, int iOverlay);

	[PreserveSig]
	int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);

	[PreserveSig]
	int AddMasked(IntPtr hbmImage, int crMask, ref int pi);

	[PreserveSig]
	int Draw(IntPtr pimldp);

	[PreserveSig]
	int Remove(int i);

	[PreserveSig]
	int GetIcon(int i, int flags, out IntPtr picon);
}

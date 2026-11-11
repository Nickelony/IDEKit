using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.FileAssociation;

/// <summary>Calls the Windows shell.</summary>
[SupportedOSPlatform("windows")]
internal static class FileAssociationInterop
{
	private const uint AssociationChanged = 0x08000000;
	private const uint IdList = 0;

	/// <summary>Broadcasts that file associations changed.</summary>
	internal static void NotifyAssociationChanged() =>
		SHChangeNotify(eventId: AssociationChanged, flags: IdList, item1: IntPtr.Zero, item2: IntPtr.Zero);

	[DllImport("shell32.dll")]
	private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}

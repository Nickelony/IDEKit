using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nickelony.Toolkit.Testing;

/// <summary>
/// Serves a pipe name as a process of low integrity would while the application is off: the same user owns it, and its label is low.
/// </summary>
/// <remarks>
/// A process of low integrity creates its pipe with the low label. The squatter labels the pipe of the test process the same way, which a
/// process may do for a level at or below its own, and which needs no privilege. A pipe that the process creates with an explicit label
/// would do as well, but a label that the pipe gets after its creation is the one the managed pipe security can set.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class FakeLowIntegrityServer
{
	private const uint LabelSecurityInformation = 0x10;

	/// <summary>Creates the server end of a pipe and gives it an integrity label.</summary>
	/// <param name="pipeName">The name of the pipe.</param>
	/// <param name="levelAlias">The SDDL alias of the level of the label; <c>LW</c> is low and <c>ME</c> is medium.</param>
	/// <returns>The server end, which the caller disposes.</returns>
	public static NamedPipeServerStream Serve(string pipeName, string levelAlias = "LW")
	{
		var security = new PipeSecurity();

		using (var identity = WindowsIdentity.GetCurrent())
		{
			security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
			security.SetOwner(identity.Owner!);
		}

		NamedPipeServerStream server = NamedPipeServerStreamAcl.Create(
			pipeName,
			PipeDirection.InOut,
			maxNumberOfServerInstances: 1,
			PipeTransmissionMode.Byte,
			PipeOptions.Asynchronous,
			inBufferSize: 0,
			outBufferSize: 0,
			security,
			HandleInheritability.None,
			additionalAccessRights: PipeAccessRights.TakeOwnership
		);

		SetLabel(server.SafePipeHandle.DangerousGetHandle(), levelAlias);

		return server;
	}

	private static void SetLabel(IntPtr handle, string levelAlias)
	{
		if (!ConvertStringSecurityDescriptorToSecurityDescriptor($"S:(ML;;NW;;;{levelAlias})", 1, out IntPtr descriptor, out _))
			throw new InvalidOperationException("The label descriptor cannot be built.");

		try
		{
			if (!GetSecurityDescriptorSacl(descriptor, out bool present, out IntPtr sacl, out _) || !present)
				throw new InvalidOperationException("The label descriptor holds no label.");

			if (SetSecurityInfo(handle, 6, LabelSecurityInformation, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, sacl) != 0)
				throw new InvalidOperationException("The pipe cannot be labeled.");
		}
		finally
		{
			_ = LocalFree(descriptor);
		}
	}

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, int revision, out IntPtr descriptor, out int size);

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetSecurityDescriptorSacl(IntPtr descriptor, [MarshalAs(UnmanagedType.Bool)] out bool present, out IntPtr sacl, [MarshalAs(UnmanagedType.Bool)] out bool defaulted);

	[DllImport("advapi32.dll")]
	private static extern uint SetSecurityInfo(IntPtr handle, int objectType, uint securityInfo, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);

	[DllImport("kernel32.dll")]
	private static extern IntPtr LocalFree(IntPtr memory);
}

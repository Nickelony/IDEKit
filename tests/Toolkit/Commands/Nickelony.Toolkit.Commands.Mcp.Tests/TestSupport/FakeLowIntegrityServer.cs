using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Serves a pipe name as a process of low integrity would while the bridge is off: the same user owns it, and its label is low.
/// </summary>
/// <remarks>
/// A process of low integrity creates its pipe with the low label. The squatter labels the pipe of the test process the same way, which a
/// process may do for a level at or below its own, and which needs no privilege.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class FakeLowIntegrityServer
{
	private const uint LabelSecurityInformation = 0x10;

	/// <summary>Creates the server end of a pipe and gives it the low integrity label.</summary>
	/// <param name="pipeName">The name of the pipe.</param>
	/// <returns>The server end, which the caller disposes.</returns>
	public static NamedPipeServerStream Serve(string pipeName)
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

		SetLowLabel(server.SafePipeHandle.DangerousGetHandle());

		return server;
	}

	private static void SetLowLabel(IntPtr handle)
	{
		if (!ConvertStringSecurityDescriptorToSecurityDescriptor("S:(ML;;NW;;;LW)", 1, out IntPtr descriptor, out _))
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

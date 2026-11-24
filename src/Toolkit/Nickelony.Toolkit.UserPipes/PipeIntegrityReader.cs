using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.UserPipes;

/// <summary>Reads the mandatory integrity label of a pipe and of the current process on Windows.</summary>
/// <remarks>
/// A process of low integrity can create a pipe under the name of a pipe that nobody serves, and the owner of that pipe is the same user, so
/// the owner check of the client end passes. The label tells the squatter apart: an object that a low-integrity process creates carries
/// that level, and a client of medium integrity refuses a server below it.
/// </remarks>
internal static class PipeIntegrityReader
{
	/// <summary>The relative identifier of the low integrity level.</summary>
	internal const int Low = 0x1000;

	/// <summary>The relative identifier of the medium integrity level, which an object without a label has.</summary>
	internal const int Medium = 0x2000;

	/// <summary>The relative identifier of the high integrity level, which an elevated process has.</summary>
	internal const int High = 0x3000;

	/// <summary>The relative identifier of the system integrity level.</summary>
	internal const int System = 0x4000;

	/// <summary>The policy bit of a label that denies a process of a lower level the write access to the object.</summary>
	internal const int NoWriteUp = 0x1;

	private const int KernelObject = 6;
	private const uint LabelSecurityInformation = 0x10;
	private const byte MandatoryLabelAceType = 0x11;
	private const int TokenIntegrityLevel = 25;
	private const uint TokenQuery = 0x8;

	/// <summary>
	/// Whether a client of an integrity level accepts a server of another: the server is at least of the medium level, or the client's own.
	/// </summary>
	/// <param name="serverLevel">The level of the label of the pipe.</param>
	/// <param name="clientLevel">The level of the process that connects.</param>
	/// <returns><see langword="true"/> when the client may talk to the server; otherwise, <see langword="false"/>.</returns>
	internal static bool Accepts(int serverLevel, int clientLevel) => serverLevel >= Medium || serverLevel == clientLevel;

	/// <summary>Reads the label of the object that a handle names.</summary>
	/// <param name="handle">The handle of the object, such as the handle of a pipe.</param>
	/// <returns>
	/// The level and the policy mask of the label; an object without a label has the medium level with no write up.
	/// </returns>
	/// <exception cref="InvalidOperationException">The security information of the handle cannot be read.</exception>
	[SupportedOSPlatform("windows")]
	internal static (int Level, int Policy) ReadLabel(IntPtr handle)
	{
		uint result = GetSecurityInfo(handle, KernelObject, LabelSecurityInformation, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out IntPtr sacl, out IntPtr descriptor);

		if (result != 0)
			throw new InvalidOperationException($"The integrity label of the pipe cannot be read (error {result}).");

		try
		{
			if (sacl == IntPtr.Zero)
				return (Medium, NoWriteUp);

			int aceCount = Marshal.ReadInt16(sacl, 4);
			int offset = 8;

			for (int index = 0; index < aceCount; index++)
			{
				byte type = Marshal.ReadByte(sacl, offset);
				int size = (ushort)Marshal.ReadInt16(sacl, offset + 2);

				if (type == MandatoryLabelAceType)
				{
					int mask = Marshal.ReadInt32(sacl, offset + 4);
					return (LastSubAuthority(sacl + offset + 8), mask);
				}

				offset += size;
			}

			return (Medium, NoWriteUp);
		}
		finally
		{
			_ = LocalFree(descriptor);
		}
	}

	/// <summary>Reads the integrity level of the token of the current process.</summary>
	/// <returns>The relative identifier of the level.</returns>
	/// <remarks>
	/// The token is the one of the process and not the one of the thread, so a thread that impersonates a client still reports the level that
	/// this process runs at.
	/// </remarks>
	/// <exception cref="InvalidOperationException">The token cannot be read.</exception>
	[SupportedOSPlatform("windows")]
	internal static int OfCurrentProcess()
	{
		if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out IntPtr token))
			throw new InvalidOperationException($"The token of the process cannot be opened (error {Marshal.GetLastWin32Error()}).");

		try
		{
			_ = GetTokenInformation(token, TokenIntegrityLevel, IntPtr.Zero, 0, out int length);

			IntPtr buffer = Marshal.AllocHGlobal(length);

			try
			{
				if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, length, out _))
					throw new InvalidOperationException($"The integrity level of the process cannot be read (error {Marshal.GetLastWin32Error()}).");

				return LastSubAuthority(Marshal.ReadIntPtr(buffer));
			}
			finally
			{
				Marshal.FreeHGlobal(buffer);
			}
		}
		finally
		{
			_ = CloseHandle(token);
		}
	}

	// The integrity level is the last sub-authority of the SID of the label: revision, count, six bytes of authority, then the sub-authorities.
	private static int LastSubAuthority(IntPtr sid)
	{
		int count = Marshal.ReadByte(sid, 1);

		return Marshal.ReadInt32(sid, 8 + (4 * (count - 1)));
	}

	[DllImport("advapi32.dll")]
	private static extern uint GetSecurityInfo(
		IntPtr handle,
		int objectType,
		uint securityInfo,
		IntPtr owner,
		IntPtr group,
		IntPtr dacl,
		out IntPtr sacl,
		out IntPtr securityDescriptor
	);

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetTokenInformation(IntPtr token, int informationClass, IntPtr information, int length, out int returnLength);

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool OpenProcessToken(IntPtr process, uint desiredAccess, out IntPtr token);

	[DllImport("kernel32.dll")]
	private static extern IntPtr GetCurrentProcess();

	[DllImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseHandle(IntPtr handle);

	[DllImport("kernel32.dll")]
	private static extern IntPtr LocalFree(IntPtr memory);
}

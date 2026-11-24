using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Nickelony.Toolkit.UserPipes.Tests;

/// <summary>
/// Runs code on the calling thread as a process of low integrity would run it, by impersonating a copy of the token of the test process
/// whose integrity level is lowered, which a process may do for a level at or below its own.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class LowIntegrityTestHelpers
{
	private const uint TokenAssignPrimary = 0x1;
	private const uint TokenDuplicate = 0x2;
	private const uint TokenQuery = 0x8;
	private const uint TokenAdjustDefault = 0x80;
	private const int SecurityImpersonation = 2;
	private const int TokenImpersonation = 2;
	private const int TokenIntegrityLevel = 25;
	private const uint SeGroupIntegrity = 0x20;

	/// <summary>Runs a function while the thread holds a token of low integrity.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="function">The function; it runs synchronously on the calling thread.</param>
	/// <returns>The result of the function.</returns>
	public static T Run<T>(Func<T> function)
	{
		using SafeAccessTokenHandle token = CreateLowToken();

		return WindowsIdentity.RunImpersonated(token, function);
	}

	private static SafeAccessTokenHandle CreateLowToken()
	{
		if (!OpenProcessToken(GetCurrentProcess(), TokenAssignPrimary | TokenDuplicate | TokenQuery | TokenAdjustDefault, out IntPtr process))
			throw new InvalidOperationException("The token of the process cannot be opened.");

		try
		{
			if (!DuplicateTokenEx(process, 0x02000000, IntPtr.Zero, SecurityImpersonation, TokenImpersonation, out IntPtr duplicate))
				throw new InvalidOperationException("The token cannot be duplicated.");

			var token = new SafeAccessTokenHandle(duplicate);

			try
			{
				LowerIntegrity(token);

				return token;
			}
			catch
			{
				token.Dispose();

				throw;
			}
		}
		finally
		{
			_ = CloseHandle(process);
		}
	}

	private static void LowerIntegrity(SafeAccessTokenHandle token)
	{
		if (!ConvertStringSidToSid("S-1-16-4096", out IntPtr sid))
			throw new InvalidOperationException("The low integrity SID cannot be built.");

		IntPtr label = IntPtr.Zero;

		try
		{
			int size = IntPtr.Size + sizeof(uint) + (IntPtr.Size == 8 ? sizeof(uint) : 0);

			label = Marshal.AllocHGlobal(size);
			Marshal.WriteIntPtr(label, 0, sid);
			Marshal.WriteInt32(label, IntPtr.Size, (int)SeGroupIntegrity);

			if (!SetTokenInformation(token, TokenIntegrityLevel, label, size + (int)GetLengthSid(sid)))
				throw new InvalidOperationException($"The integrity level of the token cannot be lowered (error {Marshal.GetLastWin32Error()}).");
		}
		finally
		{
			if (label != IntPtr.Zero)
				Marshal.FreeHGlobal(label);

			_ = LocalFree(sid);
		}
	}

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool OpenProcessToken(IntPtr process, uint desiredAccess, out IntPtr token);

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DuplicateTokenEx(
		IntPtr existing,
		uint desiredAccess,
		IntPtr attributes,
		int impersonationLevel,
		int tokenType,
		out IntPtr duplicate
	);

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetTokenInformation(SafeAccessTokenHandle token, int informationClass, IntPtr information, int length);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ConvertStringSidToSid(string sid, out IntPtr result);

	[DllImport("advapi32.dll")]
	private static extern uint GetLengthSid(IntPtr sid);

	[DllImport("kernel32.dll")]
	private static extern IntPtr GetCurrentProcess();

	[DllImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseHandle(IntPtr handle);

	[DllImport("kernel32.dll")]
	private static extern IntPtr LocalFree(IntPtr memory);
}

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>
/// Asks Windows which processes hold a path, through the file system and through the Restart Manager.
/// </summary>
/// <remarks>
/// A call that fails, or that needs a library the system lacks, answers nothing, because the locator explains a refusal
/// that already happened and a host does not fail twice.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class FileHolderInterop
{
	private const int SessionKeyLength = 32;
	private const int ErrorMoreData = 234;

	private const uint ReadAttributes = 0x80;
	private const uint BackupSemantics = 0x02000000;

	// NtQueryInformationFile: FileProcessIdsUsingFileInformation, and the status that the room given was too small.
	private const int ProcessIdsUsingFile = 47;
	private const int InfoLengthMismatch = unchecked((int)0xC0000004);

	/// <summary>
	/// The identifiers of the processes with the file or the folder at the path open, but the caller, whose probe holds
	/// it too.
	/// </summary>
	internal static IReadOnlyList<int> ProcessesHoldingPath(string path)
	{
		try
		{
			using SafeFileHandle handle = CreateFileW(
				name: path,
				access: ReadAttributes,
				share: FileShare.ReadWrite | FileShare.Delete,
				security: 0,
				mode: FileMode.Open,
				flags: BackupSemantics,
				template: 0
			);

			return handle.IsInvalid ? [] : ProcessIds(handle);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return [];
		}
	}

	/// <summary>
	/// The programs that hold any of the files open, as the Restart Manager names them; the caller is listed
	/// when it holds one.
	/// </summary>
	internal static IReadOnlyList<(int ProcessId, string Name)> ProcessesHoldingFiles(string[] asked)
	{
		if (asked.Length == 0)
			return [];

		try
		{
			char[] key = new char[SessionKeyLength + 1];

			if (RmStartSession(out uint session, 0, key) != 0)
				return [];

			try
			{
				return Listed(session, asked);
			}
			finally
			{
				_ = RmEndSession(session);
			}
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return [];
		}
	}

	private static List<int> ProcessIds(SafeFileHandle handle)
	{
		for (int size = 1024; size <= 1 << 20; size *= 8)
		{
			nint buffer = Marshal.AllocHGlobal(size);

			try
			{
				int status = NtQueryInformationFile(file: handle, status: out _, information: buffer, length: (uint)size, kind: ProcessIdsUsingFile);

				if (status == InfoLengthMismatch)
					continue;

				if (status < 0)
					return [];

				// A count, then the identifier of each process as wide as a pointer, from the first place aligned to one.
				int count = Marshal.ReadInt32(buffer);
				List<int> ids = [];

				for (int index = 0, at = nint.Size; index < count && at + nint.Size <= size; index++, at += nint.Size)
				{
					int id = (int)Marshal.ReadIntPtr(buffer, at);

					if (id != Environment.ProcessId)
						ids.Add(id);
				}

				return ids;
			}
			finally
			{
				Marshal.FreeHGlobal(buffer);
			}
		}

		return [];
	}

	private static List<(int ProcessId, string Name)> Listed(uint session, string[] files)
	{
		if (
			RmRegisterResources(session, files: (uint)files.Length, names: files, applications: 0, processes: 0, services: 0, serviceNames: null) != 0
		)
		{
			return [];
		}

		uint count = 0;

		if (RmGetList(session, out uint needed, ref count, processes: null, rebootReasons: out _) != ErrorMoreData || needed == 0)
			return [];

		var processes = new RmProcessInfo[needed];
		count = needed;

		if (RmGetList(session, needed: out _, ref count, processes, rebootReasons: out _) != 0)
			return [];

		List<(int ProcessId, string Name)> listed = [];

		for (int index = 0; index < Math.Min(count, needed); index++)
			listed.Add((processes[index].ProcessId, processes[index].AppName ?? string.Empty));

		return listed;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct IoStatusBlock
	{
		internal nint _status;
		internal nint _information;
	}

	// RM_PROCESS_INFO: the process (its identifier and start time), its name and the name of its service, and what it is.
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct RmProcessInfo
	{
		internal int ProcessId;

		internal uint StartTimeLow;
		internal uint StartTimeHigh;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
		internal string AppName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		internal string ServiceShortName;

		internal int ApplicationType;

		internal uint AppStatus;
		internal uint SessionId;

		internal int Restartable;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(
		string name,
		uint access,
		FileShare share,
		nint security,
		FileMode mode,
		uint flags,
		nint template
	);

	[DllImport("ntdll.dll")]
	private static extern int NtQueryInformationFile(SafeFileHandle file, out IoStatusBlock status, nint information, uint length, int kind);

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmStartSession(out uint session, int flags, [Out] char[] key);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmEndSession(uint session);

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmRegisterResources(
		uint session,
		uint files,
		string[] names,
		uint applications,
		nint processes,
		uint services,
		string[]? serviceNames
	);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] RmProcessInfo[]? processes, out uint rebootReasons);
}

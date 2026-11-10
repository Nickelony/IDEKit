using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.Subprocess.Windows;

/// <summary>
/// Wraps a Windows job object configured with <c>JobObjectLimitKillOnJobClose</c>, so that the processes assigned to it are forcibly terminated
/// when the last handle to the job is released, including when the host application crashes.
/// </summary>
/// <remarks>
/// <para>
/// A process that joins the job takes its later descendants into the job, so releasing the handle ends the whole tree that started
/// after the assignment. A descendant that the process started before the assignment is not in the job.
/// </para>
/// <para>
/// The job is created on the first assignment, and its handle is also released when the process ends. A failure is in the result of the call
/// that met it: <see cref="TryAssign"/> reports a failure to create the job once and declines later calls without repeating it, so one caller
/// never silences another's failure.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class KillOnCloseJobObject : IDisposable
{
	private const uint JobObjectLimitKillOnJobClose = 0x2000;

	private readonly object _syncRoot = new();
	private IntPtr _jobHandle = IntPtr.Zero;

	private bool _initializationFailed;
	private bool _isDisposed;

	private EventHandler? _processExitHandler;

	/// <summary>Initializes a job object that creates its native job on the first assignment.</summary>
	public KillOnCloseJobObject() { }

	/// <summary>Releases the job handle, which terminates every process still assigned to the job (kill-on-close).</summary>
	/// <remarks>
	/// A disposed instance assigns no process, so a late assignment cannot create a job that nothing releases.
	/// </remarks>
	public void Dispose()
	{
		lock (_syncRoot)
		{
			_isDisposed = true;

			if (_processExitHandler is { } handler)
			{
				AppDomain.CurrentDomain.ProcessExit -= handler;
				_processExitHandler = null;
			}

			ReleaseJobHandle();
		}
	}

	/// <summary>Assigns <paramref name="process"/> to the job, so the job ends it when the last handle to the job is released.</summary>
	/// <param name="process">The process to assign.</param>
	/// <param name="failure">
	/// The failure of this call, or <see langword="null"/> when the call assigned nothing and met no failure of its own.
	/// </param>
	/// <returns>
	/// <see langword="true"/> after the assignment; otherwise, <see langword="false"/>. A call after the job was disposed, or after an earlier call
	/// could not create the job, returns <see langword="false"/> with no failure, because that earlier call reported it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="process"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The method never throws for a failed assignment. The operating system refuses, for example, a process that has already exited and a process
	/// that already sits in a job that forbids nesting.
	/// </remarks>
	public bool TryAssign(Process process, out JobObjectFailure? failure)
	{
		ArgumentNullException.ThrowIfNull(process);

		failure = null;

		try
		{
			IntPtr jobHandle = EnsureJobHandle(out failure);

			if (jobHandle == IntPtr.Zero)
				return false;

			if (!AssignProcessToJobObject(jobHandle, process.Handle))
			{
				int errorCode = Marshal.GetLastWin32Error();

				// ERROR_ACCESS_DENIED is expected when the process is already inside an unbreakable job.
				failure = Failed($"AssignProcessToJobObject failed with Win32 error {errorCode}.");

				return false;
			}

			return true;
		}
		catch (Exception exception)
		{
			failure = Failed("The process could not be bound to the kill-on-close job object.", exception);
			return false;
		}
	}

	/// <summary>Creates or returns the kill-on-close job-object handle.</summary>
	/// <param name="failure">The failure of this call to create the job, or <see langword="null"/> when this call met none.</param>
	/// <returns>The job handle, or <see cref="IntPtr.Zero"/> when initialization failed or the job was disposed.</returns>
	private IntPtr EnsureJobHandle(out JobObjectFailure? failure)
	{
		failure = null;

		// Double-checked initialization: the lock publishes the handle and the failure flag, while concurrent
		// callers read them with acquire semantics so a half-initialized state is never observed.
		IntPtr jobHandle = Volatile.Read(ref _jobHandle);

		if (jobHandle != IntPtr.Zero)
			return jobHandle;

		if (Volatile.Read(ref _initializationFailed))
			return IntPtr.Zero;

		lock (_syncRoot)
		{
			if (_jobHandle != IntPtr.Zero)
				return _jobHandle;

			if (_initializationFailed || _isDisposed)
				return IntPtr.Zero;

			IntPtr handle = CreateJobObject(IntPtr.Zero, lpName: null);

			if (handle == IntPtr.Zero)
			{
				_initializationFailed = true;
				failure = Failed($"CreateJobObject returned NULL (Win32 error {Marshal.GetLastWin32Error()}).");

				return IntPtr.Zero;
			}

			JobObjectExtendedLimitInformation extendedLimit = default;
			extendedLimit._basicLimitInformation._limitFlags = JobObjectLimitKillOnJobClose;

			int payloadSize = Marshal.SizeOf<JobObjectExtendedLimitInformation>();
			IntPtr payloadPointer = Marshal.AllocHGlobal(payloadSize);

			try
			{
				Marshal.StructureToPtr(extendedLimit, payloadPointer, fDeleteOld: false);

				if (
					!SetInformationJobObject(
						hJob: handle,
						infoType: JobObjectInformationClass.ExtendedLimitInformation,
						lpJobObjectInfo: payloadPointer,
						cbJobObjectInfoLength: (uint)payloadSize
					)
				)
				{
					int errorCode = Marshal.GetLastWin32Error();

					CloseHandle(handle);

					_initializationFailed = true;
					failure = Failed($"SetInformationJobObject failed with Win32 error {errorCode}.");

					return IntPtr.Zero;
				}
			}
			finally
			{
				Marshal.FreeHGlobal(payloadPointer);
			}

			_jobHandle = handle;
			_processExitHandler = (_, _) => ReleaseJobHandle();
			AppDomain.CurrentDomain.ProcessExit += _processExitHandler;

			return handle;
		}
	}

	private static JobObjectFailure Failed(string reason, Exception? exception = null) => new() { Reason = reason, Exception = exception };

	/// <summary>Closes the job handle, if one exists, and terminates every process still assigned to it.</summary>
	private void ReleaseJobHandle()
	{
		// Exchanging the field first makes the release idempotent: a repeated release (the process-exit handler and
		// a test reset can each run) observes IntPtr.Zero and never closes a handle whose value was reused.
		IntPtr handle = Interlocked.Exchange(ref _jobHandle, IntPtr.Zero);

		if (handle != IntPtr.Zero)
			CloseHandle(handle);
	}

	private enum JobObjectInformationClass
	{
		ExtendedLimitInformation = 9,
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct IoCounters
	{
		internal ulong _readOperationCount;
		internal ulong _writeOperationCount;
		internal ulong _otherOperationCount;
		internal ulong _readTransferCount;
		internal ulong _writeTransferCount;
		internal ulong _otherTransferCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct JobObjectBasicLimitInformation
	{
		internal long _perProcessUserTimeLimit;
		internal long _perJobUserTimeLimit;

		internal uint _limitFlags;

		internal UIntPtr _minimumWorkingSetSize;
		internal UIntPtr _maximumWorkingSetSize;

		internal uint _activeProcessLimit;
		internal UIntPtr _affinity;

		internal uint _priorityClass;
		internal uint _schedulingClass;
	}

	/// <summary>Mirrors the native <c>JOBOBJECT_EXTENDED_LIMIT_INFORMATION</c> layout; field order and size must match.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct JobObjectExtendedLimitInformation
	{
		internal JobObjectBasicLimitInformation _basicLimitInformation;
		internal IoCounters _ioInfo;

		internal UIntPtr _processMemoryLimit;
		internal UIntPtr _jobMemoryLimit;
		internal UIntPtr _peakProcessMemoryUsed;
		internal UIntPtr _peakJobMemoryUsed;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetInformationJobObject(
		IntPtr hJob,
		JobObjectInformationClass infoType,
		IntPtr lpJobObjectInfo,
		uint cbJobObjectInfoLength
	);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseHandle(IntPtr hObject);
}

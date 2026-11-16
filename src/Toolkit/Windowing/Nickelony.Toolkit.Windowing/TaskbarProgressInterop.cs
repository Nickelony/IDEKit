using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.Windowing;

/// <summary>Shows progress on the taskbar button of a window through the taskbar list of the Windows shell.</summary>
/// <remarks>
/// A shell that offers no taskbar list, or an interface that it does not answer,
/// makes <see cref="OpenWin32"/> answer <see langword="null"/>, so a host on such a system goes on without progress.
/// </remarks>
internal static class TaskbarProgressInterop
{
	// The progress value is a count of units out of a total, so a fraction becomes a whole number of units of this size.
	private const ulong UnitsInTotal = 10_000;

	// TBPFLAG: TBPF_NOPROGRESS, TBPF_INDETERMINATE, TBPF_NORMAL, TBPF_ERROR and TBPF_PAUSED.
	private const int NoProgress = 0x0;
	private const int Indeterminate = 0x1;
	private const int Normal = 0x2;
	private const int Error = 0x4;
	private const int Paused = 0x8;

	internal static Action<TaskbarProgressState, double>? OpenWin32(nint window)
	{
		if (!OperatingSystem.IsWindows() || window == 0)
			return null;

		try
		{
			var list = (ITaskbarList)(object)new TaskbarList();

			if (list.HrInit() < 0)
				return null;

			return (state, fraction) => Show(list, window, state, fraction);
		}
		catch (Exception exception) when (exception is COMException or InvalidCastException or PlatformNotSupportedException)
		{
			return null;
		}
	}

	// The calls answer an HRESULT that says nothing a host could act on: the shell drops a call made before the taskbar button exists, and a
	// button that is gone has nothing to show. A value call comes first, because it also switches an indeterminate or empty bar to the normal one,
	// and the state call that follows then sets the color the host asked for.
	private static void Show(ITaskbarList list, nint window, TaskbarProgressState state, double fraction)
	{
		int flag = state switch
		{
			TaskbarProgressState.Indeterminate => Indeterminate,
			TaskbarProgressState.Normal => Normal,
			TaskbarProgressState.Error => Error,
			TaskbarProgressState.Paused => Paused,
			_ => NoProgress,
		};

		if (state is TaskbarProgressState.Normal or TaskbarProgressState.Error or TaskbarProgressState.Paused)
			_ = list.SetProgressValue(window, (ulong)Math.Round(fraction * UnitsInTotal), UnitsInTotal);

		_ = list.SetProgressState(window, flag);
	}

	// The shell implements ITaskbarList3, which extends ITaskbarList2 and ITaskbarList. The members that the progress needs are the last that this
	// declaration lists, so the ones before them keep the vtable order of the three interfaces.
	[ComImport]
	[Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface ITaskbarList
	{
		[PreserveSig]
		int HrInit();

		[PreserveSig]
		int AddTab(nint window);

		[PreserveSig]
		int DeleteTab(nint window);

		[PreserveSig]
		int ActivateTab(nint window);

		[PreserveSig]
		int SetActiveAlt(nint window);

		[PreserveSig]
		int MarkFullscreenWindow(nint window, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);

		[PreserveSig]
		int SetProgressValue(nint window, ulong completed, ulong total);

		[PreserveSig]
		int SetProgressState(nint window, int flags);
	}

	[ComImport]
	[Guid("56fdf344-fd6d-11d0-958a-006097c9a090")]
	[ClassInterface(ClassInterfaceType.None)]
	private sealed class TaskbarList;
}

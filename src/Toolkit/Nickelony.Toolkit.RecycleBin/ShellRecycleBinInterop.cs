using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.RecycleBin;

/// <summary>Runs one delete through the <c>IFileOperation</c> object of the Windows shell, allowing undo and no user interface.</summary>
[SupportedOSPlatform("windows")]
internal static class ShellRecycleBinInterop
{
	// FOF_NO_UI (FOF_SILENT, FOF_NOCONFIRMATION, FOF_NOCONFIRMMKDIR and FOF_NOERRORUI) with FOF_ALLOWUNDO, which asks for the recycle bin, and
	// FOFX_EARLYFAILURE to stop at the first error.
	private const uint OperationFlags = 0x0614 | 0x0040 | 0x00100000;

	// TSF_DELETE_RECYCLE_IF_POSSIBLE: the shell sets it for an item that it is going to recycle and leaves it out for one that it is going to
	// delete for good.
	private const uint RecycleIfPossible = 0x80;

	private const int Aborted = unchecked((int)0x80004004);

	// SIGDN_FILESYSPATH: the display name of a shell item as its path in the file system.
	private const uint FileSystemPath = 0x80058000;

	/// <summary>Moves an existing file or folder to the recycle bin, on the calling thread, which has to be a single-threaded apartment.</summary>
	/// <param name="path">The full path of the item.</param>
	/// <returns>The full path of the item inside the recycle bin, as the shell reports it.</returns>
	/// <exception cref="IOException">
	/// The shell would delete the item for good, the operation failed, the item is still in its place, or the item left its place
	/// and the shell gave no readable place for it in the recycle bin, which the message tells apart from a shell that reported
	/// the item as deleted without one.
	/// </exception>
	internal static string MoveToRecycleBin(string path)
	{
		var operation = (IFileOperation)new FileOperation();
		var observer = new RecycleOnlyObserver();

		try
		{
			operation.SetOperationFlags(OperationFlags);
			operation.Advise(observer, out uint cookie);

			Guid shellItemId = typeof(IShellItem).GUID;

			SHCreateItemFromParsingName(path, bindContext: 0, ref shellItemId, out IShellItem item);

			try
			{
				operation.DeleteItem(item, observer: null);

				int result = operation.PerformOperations();
				bool aborted = operation.GetAnyOperationsAborted();

				operation.Unadvise(cookie);

				if (observer.WouldDeletePermanently)
					throw new IOException($"The item '{path}' cannot be moved into the recycle bin of its drive, so it was left as it is.");

				int error = Math.Min(result, observer.DeleteResult);

				if (error < 0 || aborted)
				{
					throw new IOException(
						$"The item '{path}' could not be moved into the recycle bin (0x{error:X8}).",
						error < 0 ? Marshal.GetExceptionForHR(error) : null
					);
				}
			}
			finally
			{
				_ = Marshal.ReleaseComObject(item);
			}
		}
		finally
		{
			_ = Marshal.ReleaseComObject(operation);
		}

		if (File.Exists(path) || Directory.Exists(path))
			throw new IOException($"The item '{path}' is still there after it was moved into the recycle bin.");

		if (!string.IsNullOrEmpty(observer.RecycledPath))
			return observer.RecycledPath;

		if (observer.ReportedDeletedWithoutLocation)
		{
			throw new IOException(
				$"The item '{path}' left its place and the shell reported it as deleted without a place in the recycle bin, so it may have been deleted for good."
			);
		}

		throw new IOException(
			$"The item '{path}' left its place, but the shell gave no readable place for it in the recycle bin, so where it is cannot be told.",
			observer.LocationFailure
		);
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
	private static extern void SHCreateItemFromParsingName(string path, nint bindContext, ref Guid interfaceId, out IShellItem item);

	// Stops the operation before the shell deletes an item that it cannot recycle, keeps the error of a delete that failed, and keeps
	// where the shell put an item that it recycled.
	[ComVisible(true)]
	private sealed class RecycleOnlyObserver : IFileOperationProgressObserver
	{
		internal bool WouldDeletePermanently { get; private set; }

		internal int DeleteResult { get; private set; }

		internal string? RecycledPath { get; private set; }

		internal Exception? LocationFailure { get; private set; }

		// The shell passed no new item with a success result, which it documents as an item that was fully deleted.
		internal bool ReportedDeletedWithoutLocation { get; private set; }

		public int PreDeleteItem(uint flags, nint item)
		{
			if ((flags & RecycleIfPossible) != 0)
				return 0;

			WouldDeletePermanently = true;

			return Aborted;
		}

		public int PostDeleteItem(uint flags, nint item, int result, nint newlyCreated)
		{
			if (result < 0 && result != Aborted)
				DeleteResult = result;
			else if (result >= 0 && newlyCreated == 0)
				ReportedDeletedWithoutLocation = true;
			else if (result >= 0)
				ReadRecycledPath(newlyCreated);

			return 0;
		}

		// The shell owns the pointer for the duration of the call, so the item is wrapped for a moment and released again. A failure is
		// kept and not thrown: nothing may cross back into the shell, because an exception there only becomes an error code of an
		// operation that already recycled the item.
		private void ReadRecycledPath(nint newlyCreated)
		{
			IShellItem? recycled = null;
			nint name = 0;

			try
			{
				recycled = (IShellItem)Marshal.GetObjectForIUnknown(newlyCreated);

				int hr = recycled.GetDisplayName(FileSystemPath, out name);

				if (hr < 0)
					LocationFailure = Marshal.GetExceptionForHR(hr) ?? new IOException($"The shell could not name the recycled item (0x{hr:X8}).", hr);
				else
					RecycledPath = Marshal.PtrToStringUni(name);
			}
			catch (Exception exception)
			{
				LocationFailure = exception;
			}
			finally
			{
				if (name != 0)
					Marshal.FreeCoTaskMem(name);

				if (recycled is not null)
					_ = Marshal.ReleaseComObject(recycled);
			}
		}

		public int StartOperations() => 0;

		public int FinishOperations(int result) => 0;

		public int PreRenameItem(uint flags, nint item, nint newName) => 0;

		public int PostRenameItem(uint flags, nint item, nint newName, int result, nint newlyCreated) => 0;

		public int PreMoveItem(uint flags, nint item, nint destination, nint newName) => 0;

		public int PostMoveItem(uint flags, nint item, nint destination, nint newName, int result, nint newlyCreated) => 0;

		public int PreCopyItem(uint flags, nint item, nint destination, nint newName) => 0;

		public int PostCopyItem(uint flags, nint item, nint destination, nint newName, int result, nint newlyCreated) => 0;

		public int PreNewItem(uint flags, nint destination, nint newName) => 0;

		public int PostNewItem(uint flags, nint destination, nint newName, nint templateName, uint attributes, int result, nint newItem) => 0;

		public int UpdateProgress(uint workTotal, uint workSoFar) => 0;

		public int ResetTimer() => 0;

		public int PauseTimer() => 0;

		public int ResumeTimer() => 0;
	}

	[ComImport]
	[Guid("3ad05575-8857-4850-9277-11b85bdb8e09")]
	private class FileOperation;

	// The members are in the order of the interface table in shobjidl_core.h; only GetDisplayName is called.
	[ComImport]
	[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellItem
	{
		void BindToHandler(nint bindContext, ref Guid handlerId, ref Guid interfaceId, out nint result);

		void GetParent(out IShellItem parent);

		// The name is a string that the caller frees with CoTaskMemFree, so it is read by hand and a failure is a result and not an exception.
		[PreserveSig]
		int GetDisplayName(uint nameType, out nint name);

		void GetAttributes(uint mask, out uint attributes);

		void Compare(IShellItem other, uint hint, out int order);
	}

	// The members are in the order of the interface table in shobjidl_core.h; the ones that are not called keep their slots.
	[ComImport]
	[Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IFileOperation
	{
		void Advise(IFileOperationProgressObserver observer, out uint cookie);

		void Unadvise(uint cookie);

		void SetOperationFlags(uint flags);

		void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);

		void SetProgressDialog(nint dialog);

		void SetProperties(nint properties);

		void SetOwnerWindow(nint owner);

		void ApplyPropertiesToItem(IShellItem item);

		void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object items);

		void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressObserver? observer);

		void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string newName);

		void MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, IFileOperationProgressObserver? observer);

		void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem destination);

		void CopyItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? copyName, IFileOperationProgressObserver? observer);

		void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem destination);

		void DeleteItem(IShellItem item, IFileOperationProgressObserver? observer);

		void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object items);

		void NewItem(
			IShellItem destination,
			uint attributes,
			[MarshalAs(UnmanagedType.LPWStr)] string name,
			[MarshalAs(UnmanagedType.LPWStr)] string? templateName,
			IFileOperationProgressObserver? observer
		);

		[PreserveSig]
		int PerformOperations();

		[return: MarshalAs(UnmanagedType.Bool)]
		bool GetAnyOperationsAborted();
	}

	[ComImport]
	[Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IFileOperationProgressObserver
	{
		[PreserveSig]
		int StartOperations();

		[PreserveSig]
		int FinishOperations(int result);

		[PreserveSig]
		int PreRenameItem(uint flags, nint item, nint newName);

		[PreserveSig]
		int PostRenameItem(uint flags, nint item, nint newName, int result, nint newlyCreated);

		[PreserveSig]
		int PreMoveItem(uint flags, nint item, nint destination, nint newName);

		[PreserveSig]
		int PostMoveItem(uint flags, nint item, nint destination, nint newName, int result, nint newlyCreated);

		[PreserveSig]
		int PreCopyItem(uint flags, nint item, nint destination, nint newName);

		[PreserveSig]
		int PostCopyItem(uint flags, nint item, nint destination, nint newName, int result, nint newlyCreated);

		[PreserveSig]
		int PreDeleteItem(uint flags, nint item);

		[PreserveSig]
		int PostDeleteItem(uint flags, nint item, int result, nint newlyCreated);

		[PreserveSig]
		int PreNewItem(uint flags, nint destination, nint newName);

		[PreserveSig]
		int PostNewItem(uint flags, nint destination, nint newName, nint templateName, uint attributes, int result, nint newItem);

		[PreserveSig]
		int UpdateProgress(uint workTotal, uint workSoFar);

		[PreserveSig]
		int ResetTimer();

		[PreserveSig]
		int PauseTimer();

		[PreserveSig]
		int ResumeTimer();
	}
}

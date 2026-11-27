using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Hands a rewritten executable to the Windows loader, which is the judge of a layout that the managed parser accepts.
/// </summary>
internal static class WindowsLoaderTestHelpers
{
	private const uint LoadLibraryAsDataFile = 0x00000002;
	private const uint LoadLibraryAsImageResource = 0x00000020;
	private const int GroupIconResourceType = 14;

	/// <summary>
	/// Maps the file the way a resource viewer does, once as a data file and once as an image, and reads the size of its
	/// group icon resource through the loader.
	/// </summary>
	/// <returns>The size in bytes of the group icon resource that the loader found in the file.</returns>
	internal static int LoadGroupIcon(string path, int groupId)
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The loader belongs to Windows.");

		int size = 0;

		foreach (uint flags in new[] { LoadLibraryAsDataFile, LoadLibraryAsImageResource })
		{
			IntPtr module = LoadLibraryExW(path, IntPtr.Zero, flags);

			Assert.AreNotEqual(IntPtr.Zero, module, $"The loader refuses {path} with the flags 0x{flags:X}: error {Marshal.GetLastWin32Error()}.");

			try
			{
				IntPtr resource = FindResourceW(module, (IntPtr)groupId, (IntPtr)GroupIconResourceType);

				Assert.AreNotEqual(IntPtr.Zero, resource, $"The loader finds no group icon in {path} with the flags 0x{flags:X}.");

				size = (int)SizeofResource(module, resource);
			}
			finally
			{
				FreeLibrary(module);
			}
		}

		return size;
	}

	/// <summary>Whether the loader maps the file as a data file, which says that the file is a valid input to compare with.</summary>
	internal static bool LoadsAsDataFile(string path)
	{
		IntPtr module = LoadLibraryExW(path, IntPtr.Zero, LoadLibraryAsDataFile);

		if (module == IntPtr.Zero)
			return false;

		FreeLibrary(module);
		return true;
	}

	/// <summary>Starts the executable and waits for it to end.</summary>
	/// <returns>The exit code of the process.</returns>
	internal static async Task<int> RunAsync(string path, CancellationToken cancellationToken)
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows runs a PE image.");

		using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true });

		Assert.IsNotNull(process);

		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		timeout.CancelAfter(TimeSpan.FromSeconds(20));

		try
		{
			await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			process.Kill(entireProcessTree: true);
			throw;
		}

		return process.ExitCode;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr LoadLibraryExW(string fileName, IntPtr file, uint flags);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr FindResourceW(IntPtr module, IntPtr name, IntPtr type);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern uint SizeofResource(IntPtr module, IntPtr resource);

	[DllImport("kernel32.dll")]
	private static extern bool FreeLibrary(IntPtr module);
}

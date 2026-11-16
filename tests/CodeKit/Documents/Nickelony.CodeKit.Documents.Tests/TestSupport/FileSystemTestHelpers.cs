using System.Diagnostics;
using System.Security.Cryptography;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Builds the primitives, the hashes and the links that the tests of the local file-system collaborators share.
/// </summary>
internal static class FileSystemTestHelpers
{
	internal const int SharingViolation = unchecked((int)0x80070020);
	internal const int LockViolation = unchecked((int)0x80070021);
	internal const int UnableToRemoveReplaced = unchecked((int)0x80070497);
	internal const int UnableToMoveReplacement = unchecked((int)0x80070498);
	internal const int UnableToMoveReplacement2 = unchecked((int)0x80070499);
	internal const int GenericIOFailure = unchecked((int)0x80131620);

	/// <summary>The local operations, with the given operations substituted.</summary>
	internal static FileSystemPrimitives Primitives(
		Action<string, string, string>? replace = null,
		Action<string, string>? moveFile = null,
		Action<string, string>? moveDirectory = null,
		Action<string>? deleteFile = null
	)
	{
		FileSystemPrimitives local = FileSystemPrimitives.Default;

		return new FileSystemPrimitives(
			Atomic: new AtomicFilePrimitives
			{
				ReplaceFile = replace ?? local.Atomic.ReplaceFile,
				MoveFile = moveFile ?? local.Atomic.MoveFile,
				DeleteFile = deleteFile ?? local.Atomic.DeleteFile,
			},

			MoveDirectory: moveDirectory ?? local.MoveDirectory
		);
	}

	/// <summary>The hash that a stamp records for the bytes.</summary>
	internal static string HashOf(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

	/// <summary>
	/// Creates a symbolic link to a file, or returns <see langword="false"/> where the process may not create one.
	/// </summary>
	internal static bool TryCreateFileLink(string link, string target)
	{
		try
		{
			File.CreateSymbolicLink(link, target);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			return false;
		}
	}

	/// <summary>
	/// Creates a link to a directory, or returns <see langword="false"/> where the process may create
	/// neither a symbolic link nor, on Windows, a junction.
	/// </summary>
	/// <remarks>
	/// A symbolic link needs a privilege on Windows, whereas a junction does not.
	/// </remarks>
	internal static bool TryCreateDirectoryLink(string link, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(link, target);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			if (!OperatingSystem.IsWindows())
				return false;
		}

		using var process = Process.Start(
			new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardOutput = true,
			}
		);

		process?.WaitForExit();

		return process?.ExitCode == 0 && Directory.Exists(link);
	}
}

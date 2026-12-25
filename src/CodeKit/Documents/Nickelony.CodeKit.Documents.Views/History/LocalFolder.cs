using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>Makes and deletes the folders that the files of an edit need.</summary>
/// <remarks>
/// The store moves and writes files but never makes the folders above them, which a language server takes for granted when
/// it moves a file into a new folder or creates one there. The folders are made with the local file system, because the
/// targets are local paths.
/// </remarks>
internal static class LocalFolder
{
	/// <summary>Makes the missing folders above a path.</summary>
	/// <param name="path">The path of the file or the folder that needs them.</param>
	/// <param name="made">Receives the folders that the call made, the outermost first, also when it then fails.</param>
	/// <returns>Why a folder could not be made; otherwise, <see langword="null"/>.</returns>
	internal static DocumentOperationFailure? CreateAbove(string path, ICollection<string> made)
	{
		Stack<string> missing = [];

		for (string? folder = Path.GetDirectoryName(path); folder is { Length: > 0 } && !Directory.Exists(folder); folder = Path.GetDirectoryName(folder))
			missing.Push(folder);

		foreach (string folder in missing)
		{
			if (Create(folder) is { } failure)
				return failure;

			made.Add(folder);
		}

		return null;
	}

	/// <summary>Makes a folder.</summary>
	/// <param name="path">The path of the folder.</param>
	/// <returns>Why it could not be made; otherwise, <see langword="null"/>.</returns>
	internal static DocumentOperationFailure? Create(string path)
	{
		try
		{
			_ = Directory.CreateDirectory(path);
			return null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			return DocumentOperationFailure.FromException(exception, DocumentOperationFailureCodes.CreateDirectoryFailed);
		}
	}

	/// <summary>Deletes a folder when nothing is in it.</summary>
	/// <param name="path">The path of the folder.</param>
	/// <returns><see langword="false"/> when the folder stays or is not there; a link stays too.</returns>
	internal static bool DeleteIfEmpty(string path)
	{
		try
		{
			if (new DirectoryInfo(path) is not { Exists: true, LinkTarget: null })
				return false;

			Directory.Delete(path, recursive: false);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}
}

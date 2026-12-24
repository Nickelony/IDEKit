namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// The local file system with a call at the moments at which another program can change what an operation works on.
/// </summary>
internal sealed class ScriptedFileTreeFileSystem() : WritableFileTreeFileSystemDecorator(LocalWritableFileTreeFileSystem.Instance)
{
	/// <summary>Called with the path of a copy right after it was made.</summary>
	public Action<string>? AfterCopy { get; set; }

	/// <summary>Called with the path of an item right before its delete.</summary>
	public Action<string>? BeforeDelete { get; set; }

	public override void Copy(string sourcePath, string destinationPath, bool overwrite)
	{
		base.Copy(sourcePath, destinationPath, overwrite);
		AfterCopy?.Invoke(destinationPath);
	}

	public override void Delete(string path, bool onlyIfEmpty)
	{
		BeforeDelete?.Invoke(path);
		base.Delete(path, onlyIfEmpty);
	}
}

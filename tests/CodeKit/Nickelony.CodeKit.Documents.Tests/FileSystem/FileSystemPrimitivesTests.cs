using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class FileSystemPrimitivesTests
{
	[TestMethod]
	public void Default_PublishesWithTheOperationsOfTheAtomicFilesDefault()
	{
		FileSystemPrimitives primitives = FileSystemPrimitives.Default;

		Assert.AreSame(AtomicFilePrimitives.Default.ReplaceFile, primitives.Replace);
		Assert.AreSame(AtomicFilePrimitives.Default.MoveFile, primitives.MoveFile);
		Assert.AreSame(AtomicFilePrimitives.Default.DeleteFile, primitives.DeleteFile);
	}
}

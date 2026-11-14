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
		Assert.AreSame(AtomicFilePrimitives.Default, primitives.Atomic);
	}
}

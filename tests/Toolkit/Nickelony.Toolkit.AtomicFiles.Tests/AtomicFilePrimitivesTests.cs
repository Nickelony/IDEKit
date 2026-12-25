namespace Nickelony.Toolkit.AtomicFiles.Tests;

[TestClass]
public sealed class AtomicFilePrimitivesTests
{
	private const string Destination = "destination.txt";

	private readonly Action<string, string> _move = AtomicFilePrimitives.Default.MoveFile;

	[TestMethod]
	public void MoveFile_ToAFreePath_MovesTheFile()
	{
		using TemporaryFolder directory = new();
		string source = WriteFile(directory, "source.txt", "text");
		string destination = Path.Combine(directory.Path, Destination);

		_move(source, destination);

		Assert.IsFalse(File.Exists(source));
		Assert.AreEqual("text", File.ReadAllText(destination));
	}

	[TestMethod]
	public void MoveFile_ToAPathWithAFile_ThrowsAndKeepsBothFiles()
	{
		using TemporaryFolder directory = new();
		string source = WriteFile(directory, "source.txt", "text");
		string destination = WriteFile(directory, Destination, "other");

		_ = Assert.ThrowsExactly<IOException>(() => _move(source, destination));

		Assert.AreEqual("text", File.ReadAllText(source));
		Assert.AreEqual("other", File.ReadAllText(destination));
	}

	// Two moves meet at one free path again and again. Each file has to be somewhere afterwards, whichever move comes first.
	[TestMethod]
	public async Task MoveFile_ToAPathThatAnotherMoveFillsMeanwhile_LosesNoFile()
	{
		using TemporaryFolder directory = new();

		for (int round = 0; round < 2000; round++)
		{
			string folder = Path.Combine(directory.Path, $"{round}");
			_ = Directory.CreateDirectory(folder);

			string destination = Path.Combine(folder, Destination);
			string[] sources = [Path.Combine(folder, "first.txt"), Path.Combine(folder, "second.txt")];
			using Barrier start = new(sources.Length);

			foreach (string source in sources)
				File.WriteAllText(source, source);

			await Task.WhenAll(
				sources.Select(source =>
					Task.Run(() =>
					{
						start.SignalAndWait();

						try
						{
							_move(source, destination);
						}
						catch (IOException)
						{
							// The other move came first.
						}
					})
				)
			);

			Assert.HasCount(sources.Length, Directory.GetFiles(folder), $"Round {round} lost a file.");
			Directory.Delete(folder, recursive: true);
		}
	}

	private static string WriteFile(TemporaryFolder directory, string name, string text)
	{
		string path = directory.GetFilePath(name);
		File.WriteAllText(path, text);

		return path;
	}
}

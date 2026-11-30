using System.IO.Pipes;

namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the guard against paths that make Windows connect somewhere: a path on a server or a share that the folder does not
/// name is outside without a call, and a pipe, the IPC share and a WebDAV host are never opened.
/// </summary>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
public sealed class LocalPathFinalPathNetworkTests
{
	private static readonly LocalPathComparisonPolicy s_policy = LocalPathComparisonPolicy.CaseInsensitive;

	[TestMethod]
	[DataRow(@"\\localhost\pipe\{0}")]
	[DataRow(@"//localhost/pipe/{0}")]
	[DataRow(@"\\LOCALHOST\PIPE\{0}")]
	[DataRow(@"\\?\UNC\localhost\pipe\{0}")]
	public async Task IsFolderOrDescendantThroughLinks_OfAPathOnTheLocalPipeShare_NeverConnectsToThePipe(string pathFormat)
	{
		using var folder = new LinkedFolder();

		string name = "finalpath-" + Guid.NewGuid().ToString("N");
		string path = string.Format(null, pathFormat, name);

		using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		Task connection = server.WaitForConnectionAsync();

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(path, folder.Root, s_policy));
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(path, folder.Root, new DocumentIdentityPolicy().Comparer));
		Assert.IsFalse(LocalPath.TryGetFinalPath(path, out string finalPath));
		Assert.AreEqual(string.Empty, finalPath);

		// A connection would complete the wait at once, so a wait that is still open after a moment shows that nothing connected.
		await Task.Delay(500);

		Assert.IsFalse(connection.IsCompleted, "The pipe server received a connection.");
		Assert.IsFalse(server.IsConnected, "The pipe server received a connection.");

		// The control: a client does reach the pipe by that path, so the checks above would have shown a connection.
		using var client = new NamedPipeClientStream("localhost", name, PipeDirection.InOut);

		try
		{
			await client.ConnectAsync(3000);
		}
		catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException)
		{
			Assert.Inconclusive(
				"The local pipe share cannot be reached in this session, so the test cannot show that the path would have connected."
			);
		}

		await connection.WaitAsync(TimeSpan.FromSeconds(10));

		Assert.IsTrue(server.IsConnected, "A client reaches the pipe by the path, so a connection would have been seen.");
	}

	[TestMethod]
	[DataRow(@"\\finalpath-unreachable-host.invalid\share\file.txt")]
	[DataRow(@"//finalpath-unreachable-host.invalid/share/file.txt")]
	[DataRow(@"\\?\UNC\finalpath-unreachable-host.invalid\share\file.txt")]
	[DataRow(@"\\\finalpath-unreachable-host.invalid\share\file.txt")]
	[DataRow(@"\\localhost\C$\Windows\notepad.exe")]
	[DataRow(@"\\localhost\IPC$\file.txt")]
	[DataRow(@"\\localhost@SSL\DavWWWRoot\file.txt")]
	[DataRow(@"\\localhost@8080\share\file.txt")]
	public void IsFolderOrDescendantThroughLinks_OfAPathOnAServerOrShareThatTheFolderDoesNotName_IsFalse(string path)
	{
		using var folder = new LinkedFolder();

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(path, folder.Root, s_policy));
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(path, folder.Root, new DocumentIdentityPolicy().Comparer));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAPathSpelledOnAnotherDrive_IsOutsideWithoutAnOpen()
	{
		using var folder = new LinkedFolder();

		string root = folder.CreateFolder("root");
		string other = Path.GetPathRoot(folder.Root)![0] == 'Z' ? "Y" : "Z";

		// The other drive is not the drive of the folder, so the path is outside without a call, whatever that drive holds, and a
		// junction on it that would lead into the folder is not looked at.
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(other + @":\junction-into-root\a.txt", root, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_WhenTheFolderIsOnAShare_AcceptsAPathOnThatShareAndRefusesAnother()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("inside", "a.txt");
		string inside = folder.PathOf("inside");

		string Share(string path) => $@"\\localhost\{path[0]}${path[2..]}";

		if (!File.Exists(Share(file)))
			Assert.Inconclusive("The administrative share of the drive cannot be opened in this session.");

		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Share(file), Share(inside), s_policy), "The same share.");
		Assert.IsTrue(
			LocalPath.IsFolderOrDescendantThroughLinks(Share(file).ToUpperInvariant(), Share(inside), s_policy),
			"The same share in another case."
		);
		Assert.IsFalse(
			LocalPath.IsFolderOrDescendantThroughLinks(@"\\127.0.0.1\C$\Windows\notepad.exe", Share(inside), s_policy),
			"Another server name."
		);
	}
}

using System.IO.Pipes;
using System.Text.Json;
using Nickelony.Toolkit.Commands;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Covers the workspace folders against a path that would make Windows connect somewhere: a path on a server, a share or a
/// pipe that no folder names is refused without a call to it.
/// </summary>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
public sealed class EditorCommandNetworkTests : IDisposable
{
	private readonly TemporaryFolder _folder = new("editor-network-");

	public void Dispose() => _folder.Dispose();

	[TestMethod]
	[DataRow(@"\\localhost\pipe\{0}")]
	[DataRow(@"//localhost/pipe/{0}")]
	[DataRow(@"\\localhost@SSL\DavWWWRoot\{0}")]
	[DataRow(@"\\finalpath-unreachable-host.invalid\share\{0}.lua")]
	public async Task OpenDocument_OfAPathOnAServerOrPipeThatNoFolderNames_IsRefusedWithoutConnecting(string pathFormat)
	{
		string name = "editor-" + Guid.NewGuid().ToString("N");
		string path = string.Format(null, pathFormat, name);

		using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		Task connection = server.WaitForConnectionAsync();

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [_folder.Path] });

		CommandRunResult result = await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path })}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome, result.Message);
		Assert.IsEmpty(host.Opened);

		// A connection would complete the wait at once, so a wait that is still open after a moment shows that nothing connected.
		await Task.Delay(500);

		Assert.IsFalse(connection.IsCompleted, "The pipe server received a connection.");
	}
}

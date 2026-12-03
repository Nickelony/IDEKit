using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nickelony.Toolkit.UserPipes.Tests;

/// <summary>
/// Covers the per-user pipe: its name, the rules of a name, the probe of a served pipe and the creation
/// of the server ends.
/// </summary>
[TestClass]
public sealed class UserPipeOperationsTests
{
	private static string UniqueName() => $"t{Guid.NewGuid():N}"[..20];

	[TestMethod]
	public void PipeName_OfTheSamePrefixNameAndUser_IsStableAcrossCalls() =>
		Assert.AreEqual(UserPipeOperations.PipeName("app", "tomb-editor"), UserPipeOperations.PipeName("app", "tomb-editor"));

	[TestMethod]
	public void PipeName_HoldsThePrefixTheNameAndATagOfTheUserSoUsersNeverShareAPipe()
	{
		string pipeName = UserPipeOperations.PipeName("nmcp", "tomb-editor");

		Assert.StartsWith("nmcp.tomb-editor.", pipeName);
		Assert.HasCount(8, pipeName["nmcp.tomb-editor.".Length..]);
		Assert.AreNotEqual(pipeName, UserPipeOperations.PipeName("nmcp", "tomb-viewer"));
		Assert.AreNotEqual(pipeName, UserPipeOperations.PipeName("nsi", "tomb-editor"), "Two features of one application never share a pipe.");
	}

	[TestMethod]
	public void PipeName_OfTheLongestNames_StaysWithinTheBudgetOfAMacOsSocketPath()
	{
		string name = new('n', UserPipeOperations.MaxNameCharacters);

		// The socket path is the temporary folder (about 49 characters on macOS), "CoreFxPipe_" and the pipe name, and sun_path holds 103.
		Assert.IsLessThanOrEqualTo(103 - 49 - "CoreFxPipe_".Length, UserPipeOperations.PipeName("p", name).Length);
	}

	[TestMethod]
	[DataRow("a")]
	[DataRow("tomb-editor")]
	[DataRow("Tomb.Editor_2")]
	public void ValidateName_AShortNameOfLettersDigitsAndSeparators_Passes(string name) => UserPipeOperations.ValidateName(name, nameof(name));

	[TestMethod]
	[DataRow("")]
	[DataRow("two words")]
	[DataRow("..\\up")]
	[DataRow("a/b")]
	[DataRow("tab\tname")]
	[DataRow("café")]
	[DataRow("1234567890123456789012345")]
	public void ValidateName_AnythingElse_Throws(string name)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => UserPipeOperations.ValidateName(name, nameof(name)));
		Assert.AreEqual("name", exception.ParamName);
	}

	[TestMethod]
	public void PipeName_WithABadPrefixOrName_ThrowsNamingTheParameter()
	{
		Assert.AreEqual("prefix", Assert.ThrowsExactly<ArgumentException>(() => UserPipeOperations.PipeName("a b", "name")).ParamName);
		Assert.AreEqual("name", Assert.ThrowsExactly<ArgumentException>(() => UserPipeOperations.PipeName("app", "a/b")).ParamName);
	}

	[TestMethod]
	public void IsServed_APipeNobodyListensOn_IsFalse() => Assert.IsFalse(UserPipeOperations.IsServed(UserPipeOperations.PipeName("app", UniqueName())));

	[TestMethod]
	public async Task IsServed_APipeWithAServer_IsTrue()
	{
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);

		Assert.IsTrue(UserPipeOperations.IsServed(pipeName));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task CreateServer_AFirstInstanceOfAPipeThatExists_IsRefusedOnWindowsAndLaterInstancesJoin()
	{
		// The first-instance flag is a Windows feature. Elsewhere a caller probes with IsServed before it starts.
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		await using NamedPipeServerStream first = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);

		Assert.ThrowsExactly<UnauthorizedAccessException>(() => UserPipeOperations.CreateServer(pipeName, isFirstInstance: true));

		await using NamedPipeServerStream later = UserPipeOperations.CreateServer(pipeName, isFirstInstance: false);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task ThePipe_OnWindows_AllowsOnlyTheCurrentUserAndDeniesNetworkLogons()
	{
		// The security descriptor of the pipe is a Windows feature. Elsewhere the runtime checks the user of each connection.
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);
		await using NamedPipeClientStream client = UserPipeOperations.CreateClient(pipeName);

		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		AssertDescriptor(client);
	}

	[TestMethod]
	[DataRow(PipeIntegrityReader.Low, PipeIntegrityReader.Medium, false)]
	[DataRow(PipeIntegrityReader.Low, PipeIntegrityReader.High, false)]
	[DataRow(PipeIntegrityReader.Low, PipeIntegrityReader.Low, true)]
	[DataRow(PipeIntegrityReader.Medium, PipeIntegrityReader.Medium, true)]
	[DataRow(PipeIntegrityReader.Medium, PipeIntegrityReader.High, true)]
	[DataRow(PipeIntegrityReader.High, PipeIntegrityReader.Medium, true)]
	[DataRow(PipeIntegrityReader.System, PipeIntegrityReader.High, true)]
	public void Accepts_AServerBelowTheMediumLevelAndBelowTheClient_IsRefused(int server, int client, bool accepted) =>
		Assert.AreEqual(accepted, PipeIntegrityReader.Accepts(server, client));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task CreateServer_OnWindows_DeniesAThreadOfLowIntegrityTheWriteAccessAndANewInstance()
	{
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);

		// The check is the access check of the system, which a thread of low integrity meets as a process of low integrity does.
		LowIntegrityTestHelpers.Run(() =>
		{
			using var intruder = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None);

			Assert.ThrowsExactly<UnauthorizedAccessException>(() => intruder.Connect(1000), "A client of low integrity cannot open the pipe to write.");

			Assert.ThrowsExactly<UnauthorizedAccessException>(
				() => new NamedPipeServerStream(pipeName, PipeDirection.InOut, UserPipeOperations.MaxInstances, PipeTransmissionMode.Byte, PipeOptions.None),
				"A server of low integrity cannot add an instance to the pipe."
			);

			return 0;
		});

		// The same client at the level of the process is let in.
		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await using NamedPipeClientStream client = UserPipeOperations.CreateClient(pipeName);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void OfCurrentProcess_OnAThreadOfLowIntegrity_ReportsTheLevelOfTheProcess()
	{
		int ofProcess = PipeIntegrityReader.OfCurrentProcess();

		Assert.IsGreaterThanOrEqualTo(PipeIntegrityReader.Medium, ofProcess);
		Assert.AreEqual(ofProcess, LowIntegrityTestHelpers.Run(PipeIntegrityReader.OfCurrentProcess), "The token of the thread is not the one that counts.");
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_AServerOfTheLibrary_Passes()
	{
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);
		await using NamedPipeClientStream client = UserPipeOperations.CreateClient(pipeName);

		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		UserPipeOperations.VerifyServer(client);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_ASquatterOfLowIntegrity_IsRefused()
	{
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		// The squatter is the same user, so the owner check of the client passes, and it labels the pipe low as a process of low integrity does.
		await using NamedPipeServerStream squatter = FakeLowIntegrityServer.Serve(pipeName);
		await using NamedPipeClientStream client = UserPipeOperations.CreateClient(pipeName);

		Task accepted = squatter.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		Assert.ThrowsExactly<UnauthorizedAccessException>(() => UserPipeOperations.VerifyServer(client));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_APipeWithNoLabel_HasTheMediumLevelAndPasses()
	{
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = new(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		await using NamedPipeClientStream client = UserPipeOperations.CreateClient(pipeName);

		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		UserPipeOperations.VerifyServer(client);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_ALabelThatCannotBeRead_IsRefusedAsUnverifiable()
	{
		string pipeName = UserPipeOperations.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);
		await using NamedPipeClientStream client = UserPipeOperations.CreateClient(pipeName);

		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		// A server that disconnects the pipe leaves the client connected for its own bookkeeping, and the label of the pipe cannot be read.
		server.Disconnect();

		Assert.IsTrue(client.IsConnected);

		var refusal = Assert.ThrowsExactly<UnauthorizedAccessException>(() => UserPipeOperations.VerifyServer(client));

		Assert.IsInstanceOfType<InvalidOperationException>(refusal.InnerException);
	}

	[TestMethod]
	public void VerifyServer_AClientThatIsNotConnected_Throws()
	{
		using NamedPipeClientStream client = UserPipeOperations.CreateClient(UserPipeOperations.PipeName("app", UniqueName()));

		Assert.ThrowsExactly<InvalidOperationException>(() => UserPipeOperations.VerifyServer(client));
		Assert.ThrowsExactly<ArgumentNullException>(() => UserPipeOperations.VerifyServer(null!));
	}

	public required TestContext TestContext { get; set; }

	[SupportedOSPlatform("windows")]
	private static void AssertDescriptor(NamedPipeClientStream pipe)
	{
		using var current = WindowsIdentity.GetCurrent();

		SecurityIdentifier user = current.User!;
		SecurityIdentifier owner = current.Owner!;

		var network = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);

		PipeSecurity security = pipe.GetAccessControl();
		PipeAccessRule[] rules = [.. security.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<PipeAccessRule>()];

		Assert.AreEqual(
			owner,
			security.GetOwner(typeof(SecurityIdentifier)),
			"The owner is the default owner of the token, which the client end checks."
		);

		Assert.HasCount(2, rules, "The descriptor holds a rule for the user and one that denies the network, and none for anyone else.");

		PipeAccessRule deny = rules.Single(rule => rule.AccessControlType == AccessControlType.Deny);

		Assert.AreEqual(network, deny.IdentityReference);
		Assert.AreEqual(PipeAccessRights.FullControl, deny.PipeAccessRights);

		PipeAccessRule allow = rules.Single(rule => rule.AccessControlType == AccessControlType.Allow);

		Assert.AreEqual(
			user,
			allow.IdentityReference,
			"The rule names the user and not the default owner, which is the Administrators group when the token is elevated."
		);
	}
}

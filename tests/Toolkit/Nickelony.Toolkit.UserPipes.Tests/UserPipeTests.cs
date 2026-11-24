using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nickelony.Toolkit.UserPipes.Tests;

/// <summary>
/// Covers the per-user pipe: its name, the rules of a name, the probe of a served pipe and the creation
/// of the server ends.
/// </summary>
[TestClass]
public sealed class UserPipeTests
{
	private static string UniqueName() => $"t{Guid.NewGuid():N}"[..20];

	[TestMethod]
	public void PipeName_OfTheSamePrefixNameAndUser_IsStableAcrossCalls() =>
		Assert.AreEqual(UserPipe.PipeName("app", "tomb-editor"), UserPipe.PipeName("app", "tomb-editor"));

	[TestMethod]
	public void PipeName_HoldsThePrefixTheNameAndATagOfTheUserSoUsersNeverShareAPipe()
	{
		string pipeName = UserPipe.PipeName("nmcp", "tomb-editor");

		Assert.StartsWith("nmcp.tomb-editor.", pipeName);
		Assert.HasCount(8, pipeName["nmcp.tomb-editor.".Length..]);
		Assert.AreNotEqual(pipeName, UserPipe.PipeName("nmcp", "tomb-viewer"));
		Assert.AreNotEqual(pipeName, UserPipe.PipeName("nsi", "tomb-editor"), "Two features of one application never share a pipe.");
	}

	[TestMethod]
	public void PipeName_OfTheLongestNames_StaysWithinTheBudgetOfAMacOsSocketPath()
	{
		string name = new('n', UserPipe.MaxNameLength);

		// The socket path is the temporary folder (about 49 characters on macOS), "CoreFxPipe_" and the pipe name, and sun_path holds 103.
		Assert.IsLessThanOrEqualTo(103 - 49 - "CoreFxPipe_".Length, UserPipe.PipeName("p", name).Length);
	}

	[TestMethod]
	[DataRow("a")]
	[DataRow("tomb-editor")]
	[DataRow("Tomb.Editor_2")]
	public void ValidateName_AShortNameOfLettersDigitsAndSeparators_Passes(string name) => UserPipe.ValidateName(name, nameof(name));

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
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => UserPipe.ValidateName(name, nameof(name)));
		Assert.AreEqual("name", exception.ParamName);
	}

	[TestMethod]
	public void PipeName_WithABadPrefixOrName_ThrowsNamingTheParameter()
	{
		Assert.AreEqual("prefix", Assert.ThrowsExactly<ArgumentException>(() => UserPipe.PipeName("a b", "name")).ParamName);
		Assert.AreEqual("name", Assert.ThrowsExactly<ArgumentException>(() => UserPipe.PipeName("app", "a/b")).ParamName);
	}

	[TestMethod]
	public void IsServed_APipeNobodyListensOn_IsFalse() => Assert.IsFalse(UserPipe.IsServed(UserPipe.PipeName("app", UniqueName())));

	[TestMethod]
	public async Task IsServed_APipeWithAServer_IsTrue()
	{
		string pipeName = UserPipe.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipe.CreateServer(pipeName, isFirstInstance: true);

		Assert.IsTrue(UserPipe.IsServed(pipeName));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task CreateServer_AFirstInstanceOfAPipeThatExists_IsRefusedOnWindowsAndLaterInstancesJoin()
	{
		// The first-instance flag is a Windows feature. Elsewhere a caller probes with IsServed before it starts.
		string pipeName = UserPipe.PipeName("app", UniqueName());

		await using NamedPipeServerStream first = UserPipe.CreateServer(pipeName, isFirstInstance: true);

		Assert.ThrowsExactly<UnauthorizedAccessException>(() => UserPipe.CreateServer(pipeName, isFirstInstance: true));

		await using NamedPipeServerStream later = UserPipe.CreateServer(pipeName, isFirstInstance: false);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task ThePipe_OnWindows_AllowsOnlyTheCurrentUserAndDeniesNetworkLogons()
	{
		// The security descriptor of the pipe is a Windows feature. Elsewhere the runtime checks the user of each connection.
		string pipeName = UserPipe.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipe.CreateServer(pipeName, isFirstInstance: true);
		await using NamedPipeClientStream client = UserPipe.CreateClient(pipeName);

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
	public async Task CreateServer_OnWindows_GivesThePipeALabelThatDeniesWritesFromBelow()
	{
		string pipeName = UserPipe.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipe.CreateServer(pipeName, isFirstInstance: true);

		(int level, int policy) = PipeIntegrityReader.ReadLabel(server.SafePipeHandle.DangerousGetHandle());

		// The default label of an object is the level of its creator with no write up, or the medium level of an object that has none.
		Assert.IsGreaterThanOrEqualTo(PipeIntegrityReader.Medium, level);
		Assert.AreEqual(PipeIntegrityReader.NoWriteUp, policy & PipeIntegrityReader.NoWriteUp);
		Assert.IsTrue(PipeIntegrityReader.Accepts(level, PipeIntegrityReader.OfCurrentProcess()));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_AServerOfTheLibrary_Passes()
	{
		string pipeName = UserPipe.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipe.CreateServer(pipeName, isFirstInstance: true);
		await using NamedPipeClientStream client = UserPipe.CreateClient(pipeName);

		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		UserPipe.VerifyServer(client);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_ASquatterOfLowIntegrity_IsRefused()
	{
		string pipeName = UserPipe.PipeName("app", UniqueName());

		// The squatter is the same user, so the owner check of the client passes, and it labels the pipe low as a process of low integrity does.
		await using NamedPipeServerStream squatter = CreateServerWithLabel(pipeName, "LW");
		await using NamedPipeClientStream client = UserPipe.CreateClient(pipeName);

		Task accepted = squatter.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		Assert.ThrowsExactly<UnauthorizedAccessException>(() => UserPipe.VerifyServer(client));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_APipeWithNoLabel_HasTheMediumLevelAndPasses()
	{
		string pipeName = UserPipe.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = new(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		await using NamedPipeClientStream client = UserPipe.CreateClient(pipeName);

		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		UserPipe.VerifyServer(client);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task VerifyServer_ALabelThatCannotBeRead_IsRefusedAsUnverifiable()
	{
		string pipeName = UserPipe.PipeName("app", UniqueName());

		await using NamedPipeServerStream server = UserPipe.CreateServer(pipeName, isFirstInstance: true);
		await using NamedPipeClientStream client = UserPipe.CreateClient(pipeName);

		Task accepted = server.WaitForConnectionAsync(TestContext.CancellationToken);

		await client.ConnectAsync(5000, TestContext.CancellationToken);
		await accepted;

		// A server that disconnects the pipe leaves the client connected for its own bookkeeping, and the label of the pipe cannot be read.
		server.Disconnect();

		Assert.IsTrue(client.IsConnected);

		var refusal = Assert.ThrowsExactly<UnauthorizedAccessException>(() => UserPipe.VerifyServer(client));

		Assert.IsInstanceOfType<InvalidOperationException>(refusal.InnerException);
	}

	[TestMethod]
	public void VerifyServer_AClientThatIsNotConnected_Throws()
	{
		using NamedPipeClientStream client = UserPipe.CreateClient(UserPipe.PipeName("app", UniqueName()));

		Assert.ThrowsExactly<InvalidOperationException>(() => UserPipe.VerifyServer(client));
		Assert.ThrowsExactly<ArgumentNullException>(() => UserPipe.VerifyServer(null!));
	}

	// A process of low integrity creates its pipe with the low label. The test labels the pipe of the current process the same way, which a
	// process may do for a level at or below its own, and which needs no privilege.
	[SupportedOSPlatform("windows")]
	private static NamedPipeServerStream CreateServerWithLabel(string pipeName, string levelAlias)
	{
		var security = new PipeSecurity();

		using (var identity = WindowsIdentity.GetCurrent())
		{
			security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
			security.SetOwner(identity.Owner!);
		}

		NamedPipeServerStream server = NamedPipeServerStreamAcl.Create(
			pipeName,
			PipeDirection.InOut,
			1,
			PipeTransmissionMode.Byte,
			PipeOptions.Asynchronous,
			inBufferSize: 0,
			outBufferSize: 0,
			pipeSecurity: security,
			inheritability: HandleInheritability.None,
			additionalAccessRights: PipeAccessRights.TakeOwnership
		);

		SetLabel(server.SafePipeHandle.DangerousGetHandle(), levelAlias);

		return server;
	}

	[SupportedOSPlatform("windows")]
	private static void SetLabel(IntPtr handle, string levelAlias)
	{
		const uint LabelSecurityInformation = 0x10;

		Assert.IsTrue(ConvertStringSecurityDescriptorToSecurityDescriptor($"S:(ML;;NW;;;{levelAlias})", 1, out IntPtr descriptor, out _));

		try
		{
			Assert.IsTrue(GetSecurityDescriptorSacl(descriptor, out bool present, out IntPtr sacl, out _) && present);
			Assert.AreEqual(0u, SetSecurityInfo(handle, 6, LabelSecurityInformation, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, sacl));
		}
		finally
		{
			_ = LocalFree(descriptor);
		}
	}

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, int revision, out IntPtr descriptor, out int size);

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetSecurityDescriptorSacl(IntPtr descriptor, [MarshalAs(UnmanagedType.Bool)] out bool present, out IntPtr sacl, [MarshalAs(UnmanagedType.Bool)] out bool defaulted);

	[DllImport("advapi32.dll")]
	private static extern uint SetSecurityInfo(IntPtr handle, int objectType, uint securityInfo, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);

	[DllImport("kernel32.dll")]
	private static extern IntPtr LocalFree(IntPtr memory);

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

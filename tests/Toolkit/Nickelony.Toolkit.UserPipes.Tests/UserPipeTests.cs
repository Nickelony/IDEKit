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

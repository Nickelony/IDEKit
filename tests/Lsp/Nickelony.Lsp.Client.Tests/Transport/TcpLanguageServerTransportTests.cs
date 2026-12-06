using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class TcpLanguageServerTransportTests
{
	private static readonly LanguageServerConnectRequest s_request = new() { Logger = NullLogger.Instance };

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(65536)]
	public void Attach_WithAPortOutsideTheRange_Throws(int port)
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TcpLanguageServerTransport.Attach(port));
		Assert.AreEqual("port", exception.ParamName);
	}

	[TestMethod]
	public void Launch_WithABlankExecutablePath_Throws()
	{
		ArgumentException blank = Assert.ThrowsExactly<ArgumentException>(() => TcpLanguageServerTransport.Launch("   ", 6008));
		ArgumentNullException missing = Assert.ThrowsExactly<ArgumentNullException>(() => TcpLanguageServerTransport.Launch(null!, 6008));

		Assert.AreEqual("serverExecutablePath", blank.ParamName);
		Assert.AreEqual("serverExecutablePath", missing.ParamName);
	}

	[TestMethod]
	public void ToString_NamesTheAddressAndTheExecutable()
	{
		Assert.AreEqual("tcp 127.0.0.1:6008", TcpLanguageServerTransport.Attach(6008).ToString());

		Assert.AreEqual(
			"tcp example.test:6008 started from 'server.exe'",
			TcpLanguageServerTransport.Launch("server.exe", 6008, options: new TcpLanguageServerTransportOptions { Host = "example.test" }).ToString()
		);
	}

	[TestMethod]
	public async Task ConnectAsync_WithNullRequest_ThrowsArgumentNullException()
	{
		ArgumentNullException exception = await Assert
			.ThrowsExactlyAsync<ArgumentNullException>(() => TcpLanguageServerTransport.Attach(6008).ConnectAsync(null!, CancellationToken.None))
			.ConfigureAwait(false);

		Assert.AreEqual("request", exception.ParamName);
	}

	[TestMethod]
	public async Task ConnectAsync_WithACanceledToken_ThrowsBeforeStartingAProcess()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		int guardRequests = 0;

		var transport = TcpLanguageServerTransport.Launch(
			"example-language-server.exe",
			6008,

			new LanguageServerLaunchOptions
			{
				ChildProcessLifetimeGuardFactory = () =>
				{
					guardRequests++;
					return new BoundGuard();
				},
			}
		);

		await Assert
			.ThrowsExactlyAsync<OperationCanceledException>(() => transport.ConnectAsync(s_request, cancellation.Token))
			.ConfigureAwait(false);

		Assert.AreEqual(0, guardRequests);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task ConnectAsync_ToAListeningSocket_ReturnsAProcessFreeConnectionThatCarriesBytesBothWays()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		int port = ((IPEndPoint)listener.LocalEndpoint).Port;

		Task<TcpClient> accepted = listener.AcceptTcpClientAsync(TestContext.CancellationToken).AsTask();

		ILanguageServerConnection connection = await TcpLanguageServerTransport
			.Attach(port)
			.ConnectAsync(s_request, TestContext.CancellationToken)
			.ConfigureAwait(false);

		using TcpClient server = await accepted.ConfigureAwait(false);

		try
		{
			Assert.IsNull(connection.Process, "A server the transport attaches to has no process of ours.");

			NetworkStream serverStream = server.GetStream();

			byte[] request = [1, 2, 3];
			byte[] received = new byte[request.Length];

			await connection.WriteStream.WriteAsync(request, TestContext.CancellationToken).ConfigureAwait(false);
			await connection.WriteStream.FlushAsync(TestContext.CancellationToken).ConfigureAwait(false);
			await serverStream.ReadExactlyAsync(received, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSequenceEqual(request, received);

			byte[] answer = [9, 8];
			byte[] answerReceived = new byte[answer.Length];

			await serverStream.WriteAsync(answer, TestContext.CancellationToken).ConfigureAwait(false);
			await connection.ReadStream.ReadExactlyAsync(answerReceived, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSequenceEqual(answer, answerReceived);
		}
		finally
		{
			await connection.DisposeAsync().ConfigureAwait(false);
		}
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task DisposeAsync_ClosesTheSocketAndToleratesASecondCall()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		Task<TcpClient> accepted = listener.AcceptTcpClientAsync(TestContext.CancellationToken).AsTask();

		ILanguageServerConnection connection = await TcpLanguageServerTransport
			.Attach(((IPEndPoint)listener.LocalEndpoint).Port)
			.ConnectAsync(s_request, TestContext.CancellationToken)
			.ConfigureAwait(false);

		using TcpClient server = await accepted.ConfigureAwait(false);

		await connection.DisposeAsync().ConfigureAwait(false);
		await connection.DisposeAsync().ConfigureAwait(false);

		// The end of the stream is how the server learns that the client left.
		int read = await server.GetStream().ReadAsync(new byte[1], TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, read);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task ConnectAsync_ToAPortNothingListensOn_FailsAtOnceWithASocketException()
	{
		int port = FindFreePort();

		// A server that is already running either listens or does not, so the transport tries once and does not wait for it.
		await Assert
			.ThrowsAsync<SocketException>(() => TcpLanguageServerTransport.Attach(port).ConnectAsync(s_request, TestContext.CancellationToken))
			.ConfigureAwait(false);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task ConnectAsync_WithAMissingExecutable_ThrowsAndOpensNoSocket()
	{
		string missingExecutablePath = Path.Combine(Path.GetTempPath(), $"missing-language-server-{Guid.NewGuid():N}.exe");

		await Assert
			.ThrowsAsync<System.ComponentModel.Win32Exception>(() =>
				TcpLanguageServerTransport.Launch(missingExecutablePath, FindFreePort()).ConnectAsync(s_request, TestContext.CancellationToken)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task ConnectAsync_WhenAStartedServerDoesNotListenInTime_ThrowsATimeoutAndEndsTheProcess()
	{
		int port = FindFreePort();
		var clock = new FakeTimeProvider();

		// The server stays alive and never listens, so only the listen timeout can end the wait.
		var transport = TcpLanguageServerTransport.Create(
			serverExecutablePath: "dotnet",
			port,
			launch: new LanguageServerLaunchOptions { ArgumentList = FakeServerArguments(port, "--listen-delay-ms", "600000") },
			options: new TcpLanguageServerTransportOptions { ListenTimeout = TimeSpan.FromSeconds(1) },
			timeProvider: clock
		);

		Task<ILanguageServerConnection> connecting = transport.ConnectAsync(s_request, TestContext.CancellationToken);

		while (!connecting.IsCompleted)
		{
			clock.Advance(TimeSpan.FromMilliseconds(100));
			await Task.Delay(10, TestContext.CancellationToken).ConfigureAwait(false);
		}

		TimeoutException timeout = await Assert.ThrowsExactlyAsync<TimeoutException>(() => connecting).ConfigureAwait(false);

		Assert.IsInstanceOfType<SocketException>(timeout.InnerException);
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task ConnectAsync_WithAVeryLargeListenTimeout_KeepsWaitingForAStartedServer()
	{
		using var cancellation = new CancellationTokenSource();
		using var logger = new RecordingLogger();

		int port = FindFreePort();
		var clock = new FakeTimeProvider();

		var transport = TcpLanguageServerTransport.Create(
			serverExecutablePath: "dotnet",
			port,
			launch: new LanguageServerLaunchOptions { ArgumentList = FakeServerArguments(port, "--listen-delay-ms", "600000") },
			options: new TcpLanguageServerTransportOptions { ListenTimeout = TimeSpan.MaxValue },
			timeProvider: clock
		);

		Task<ILanguageServerConnection> connecting = transport.ConnectAsync(
			new LanguageServerConnectRequest { Logger = logger },
			cancellation.Token
		);

		// A timeout near TimeSpan.MaxValue is a legal value, so the first refused attempt logs a retry and does not end the wait.
		while (!connecting.IsCompleted && !logger.Messages.Any(message => message.Contains("retrying", StringComparison.Ordinal)))
		{
			clock.Advance(TimeSpan.FromDays(365.0));
			await Task.Delay(10, TestContext.CancellationToken).ConfigureAwait(false);
		}

		Assert.IsFalse(connecting.IsCompleted, "The wait ended at the first refused attempt.");

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => connecting).ConfigureAwait(false);
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task ConnectAsync_CanceledWhileAStartedServerDoesNotListen_ThrowsCancellation()
	{
		using var cancellation = new CancellationTokenSource();

		int port = FindFreePort();

		var transport = TcpLanguageServerTransport.Launch(
			"dotnet",
			port,
			new LanguageServerLaunchOptions { ArgumentList = FakeServerArguments(port, "--listen-delay-ms", "600000") }
		);

		Task<ILanguageServerConnection> connecting = transport.ConnectAsync(s_request, cancellation.Token);

		await Task.Delay(300, TestContext.CancellationToken).ConfigureAwait(false);
		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => connecting).ConfigureAwait(false);
	}

	[TestMethod]
	public void Options_Default_PinsTheDocumentedValues()
	{
		Assert.AreEqual("127.0.0.1", TcpLanguageServerTransportOptions.Default.Host);
		Assert.AreEqual(TimeSpan.FromSeconds(30), TcpLanguageServerTransportOptions.Default.ListenTimeout);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	public void Options_BlankHost_Throws(string? host) =>
		Assert.Throws<ArgumentException>(() => TcpLanguageServerTransportOptions.Default with { Host = host! });

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void Options_ListenTimeoutThatIsNotPositive_Throws(int milliseconds)
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			TcpLanguageServerTransportOptions.Default with
			{
				ListenTimeout = TimeSpan.FromMilliseconds(milliseconds),
			}
		);

		Assert.AreEqual("ListenTimeout", exception.ParamName);
	}

	/// <summary>
	/// The arguments that start the compiled fake server on a loopback port, followed by the extra arguments.
	/// </summary>
	/// <param name="port">The port the fake server listens on.</param>
	/// <param name="extra">The further arguments.</param>
	internal static string[] FakeServerArguments(int port, params string[] extra)
	{
		List<string> arguments =
		[
			LanguageServerClientRealProcessTests.GetFakeServerAssemblyPath(),
			"--tcp-port",
			port.ToString(System.Globalization.CultureInfo.InvariantCulture),
		];

		arguments.AddRange(extra);
		return [.. arguments];
	}

	/// <summary>Finds a loopback port that nothing listens on right now.</summary>
	internal static int FindFreePort()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	/// <summary>A lifetime guard that binds every process, so a test counts the requests for one.</summary>
	private sealed class BoundGuard : IChildProcessLifetimeGuard
	{
		public ChildProcessBindResult Bind(Process process) => ChildProcessBindResult.Bound;
	}
}

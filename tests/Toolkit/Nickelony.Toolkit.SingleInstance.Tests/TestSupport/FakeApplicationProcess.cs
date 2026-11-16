using System.Diagnostics;
using System.Reflection;

namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Starts the fake application as a process of its own, so a test closes a real executable through the request
/// to close.
/// </summary>
internal sealed class FakeApplicationProcess : IDisposable
{
	private readonly Process _process;

	private FakeApplicationProcess(Process process) => _process = process;

	/// <summary>Whether the process is still running.</summary>
	public bool IsRunning => !_process.HasExited;

	/// <summary>Starts the application and waits until it owns its name.</summary>
	/// <param name="appName">The name the application acquires.</param>
	/// <param name="arguments">The flags after the name.</param>
	public static async Task<FakeApplicationProcess> StartAsync(string appName, CancellationToken cancellationToken, params string[] arguments)
	{
		var start = new ProcessStartInfo("dotnet")
		{
			RedirectStandardOutput = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};

		start.ArgumentList.Add(GetAssemblyPath());
		start.ArgumentList.Add(appName);

		foreach (string argument in arguments)
			start.ArgumentList.Add(argument);

		Process process = Process.Start(start) ?? throw new InvalidOperationException("The fake application did not start.");
		var application = new FakeApplicationProcess(process);

		string? line = await process.StandardOutput.ReadLineAsync(cancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

		if (line != "ready")
		{
			application.Dispose();

			throw new AssertFailedException(
				$"The fake application did not own '{appName}': it wrote '{line}' and exited with code {(process.HasExited ? process.ExitCode : null)}."
			);
		}

		return application;
	}

	/// <summary>A name that no other test and no application of the user owns.</summary>
	public static string NewAppName() => "t" + Guid.NewGuid().ToString("N")[..12];

	/// <summary>
	/// Reads the next line the application wrote, such as the reason of a request that it was asked to close for.
	/// </summary>
	public async Task<string?> ReadLineAsync(CancellationToken cancellationToken) =>
		await _process.StandardOutput.ReadLineAsync(cancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);

	/// <summary>Waits for the process to end, as the application does after it agreed to close.</summary>
	public bool WaitForExit(TimeSpan timeout) => _process.WaitForExit(timeout);

	public void Dispose()
	{
		try
		{
			if (!_process.HasExited)
				_process.Kill(entireProcessTree: true);

			_process.WaitForExit();
		}
		catch (InvalidOperationException)
		{
			// The process ended before it was killed.
		}
		finally
		{
			_process.Dispose();
		}
	}

	private static string GetAssemblyPath()
	{
		string? assemblyPath = typeof(FakeApplicationProcess)
			.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.FirstOrDefault(attribute => attribute.Key == "FakeApplicationAssemblyPath")
			?.Value;

		if (assemblyPath is { Length: > 0 } && File.Exists(assemblyPath))
			return assemblyPath;

		throw new AssertFailedException(
			$"The fake application assembly was not found at '{assemblyPath}'; the test-project build must produce Nickelony.Toolkit.SingleInstance.Tests.FakeApplication.dll."
		);
	}
}

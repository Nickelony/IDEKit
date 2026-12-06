namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies the read of a login shell against a scripted shell, so the platform of the test host does not matter.
/// </summary>
[TestClass]
public sealed class LoginShellEnvironmentReaderTests
{
	private const string EnvironmentFile = LoginShellEnvironmentParser.EnvironmentFileVariable;
	private const string ErrorFile = LoginShellEnvironmentParser.ErrorFileVariable;

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static LoginShellProfile Finder(IReadOnlyDictionary<string, string>? variables = null)
	{
		return new(
			IsUnixLike: true,
			IsMacOS: true,
			GetVariable: name => variables is not null && variables.TryGetValue(name, out string? value) ? value : null,
			FileExists: static path => path == "/bin/zsh"
		);
	}

	private static ProcessRunResult Exited(int exitCode) => new() { Outcome = ProcessRunOutcome.Exited, ExitCode = exitCode };

	// The scripted shell writes the text where the request says the shell writes its environment, as env -0 does.
	private static ScriptedProcessRunner Shell(string environment, string? errors = null, ProcessRunResult? result = null)
	{
		return new(request =>
		{
			File.WriteAllText(request.EnvironmentVariables[EnvironmentFile], environment);

			if (errors is not null)
				File.WriteAllText(request.EnvironmentVariables[ErrorFile], errors);

			return result ?? Exited(0);
		});
	}

	private static LoginShellEnvironmentReader Reader(
		ScriptedProcessRunner runner,
		LoginShellProfile? profile = null,
		LoginShellEnvironmentOptions? options = null
	)
	{
		return new(options, runner, profile ?? Finder());
	}

	[TestMethod]
	public async Task ReadAsync_OfAShellThatAnswers_ReturnsItsVariablesWithoutTheOnesAShellOwns()
	{
		ScriptedProcessRunner runner = Shell("PATH=/opt/homebrew/bin:/usr/bin\0DOTNET_ROOT=/usr/local/share/dotnet\0PWD=/\0SHLVL=2\0");

		LoginShellEnvironmentResult result = await Reader(runner).ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.Read, result.Outcome);
		Assert.AreEqual("/opt/homebrew/bin:/usr/bin", result.Variables["PATH"]);
		Assert.AreEqual("/usr/local/share/dotnet", result.Variables["DOTNET_ROOT"]);
		Assert.HasCount(2, result.Variables);
		Assert.AreEqual("/bin/zsh", result.ShellPath);
	}

	[TestMethod]
	public async Task ReadAsync_StartsTheShellAsALoginAndInteractiveShellThatWritesToTheNamedFile()
	{
		ScriptedProcessRunner runner = Shell("PATH=/usr/bin\0");

		await Reader(runner, options: new LoginShellEnvironmentOptions { Timeout = TimeSpan.FromSeconds(3) }).ReadAsync(Token);

		ProcessRunRequest request = runner.Requests.Single();

		Assert.AreEqual("/bin/sh", request.FileName);
		Assert.AreSequenceEqual(["-c", request.ArgumentList[1], "sh", "/bin/zsh"], [.. request.ArgumentList]);

		Assert.Contains("-l -i -c", request.ArgumentList[1]);
		Assert.Contains($"> \"${EnvironmentFile}\"", request.ArgumentList[1]);
		Assert.Contains($">/dev/null 2>\"${ErrorFile}\"", request.ArgumentList[1]);

		Assert.AreEqual("1", request.EnvironmentVariables["VSCODE_RESOLVING_ENVIRONMENT"]);
		Assert.AreEqual("1", request.EnvironmentVariables["INTELLIJ_ENVIRONMENT_READER"]);
		Assert.IsTrue(request.CloseStandardInput);
		Assert.IsFalse(request.RedirectStandardOutput, "A job that the profile leaves running must hold no pipe of the read.");
		Assert.AreEqual(TimeSpan.FromSeconds(3), request.Timeout);
	}

	[TestMethod]
	public async Task ReadAsync_TakesTheShellThatTheShellVariableNames()
	{
		ScriptedProcessRunner runner = Shell("A=1\0");

		LoginShellProfile profile = Finder(new Dictionary<string, string> { ["SHELL"] = "/custom/fish" }) with
		{
			FileExists = static path => path == "/custom/fish",
		};

		await Reader(runner, profile).ReadAsync(Token);

		Assert.AreEqual("/custom/fish", runner.Requests.Single().ArgumentList[3]);
	}

	[TestMethod]
	public async Task ReadAsync_TakesTheShellOfTheOptionsBeforeTheShellVariable()
	{
		ScriptedProcessRunner runner = Shell("A=1\0");
		LoginShellProfile profile = Finder(new Dictionary<string, string> { ["SHELL"] = "/bin/zsh" }) with { FileExists = static _ => true };

		await Reader(runner, profile, new LoginShellEnvironmentOptions { ShellPath = "/opt/bin/nu" }).ReadAsync(Token);

		Assert.AreEqual("/opt/bin/nu", runner.Requests.Single().ArgumentList[3]);
	}

	[TestMethod]
	public async Task ReadAsync_RemovesItsTemporaryFiles()
	{
		ScriptedProcessRunner runner = Shell("A=1\0");

		await Reader(runner).ReadAsync(Token);

		ProcessRunRequest request = runner.Requests.Single();

		Assert.IsFalse(File.Exists(request.EnvironmentVariables[EnvironmentFile]));
		Assert.IsFalse(File.Exists(request.EnvironmentVariables[ErrorFile]));
	}

	[TestMethod]
	public async Task ReadAsync_OnAPlatformWithoutLoginShells_DoesNothing()
	{
		ScriptedProcessRunner runner = Shell("A=1\0");
		LoginShellProfile windows = Finder() with { IsUnixLike = false, IsMacOS = false };

		LoginShellEnvironmentResult result = await Reader(runner, windows).ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.NotNeeded, result.Outcome);
		Assert.IsEmpty(result.Variables);
		Assert.IsNull(result.ShellPath);
		Assert.IsEmpty(runner.Requests);
	}

	[TestMethod]
	public async Task ReadAsync_InAHostStartedFromATerminal_DoesNothing()
	{
		ScriptedProcessRunner runner = Shell("A=1\0");

		LoginShellEnvironmentResult result = await Reader(runner, Finder(new Dictionary<string, string> { ["TERM"] = "xterm-256color" }))
			.ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.NotNeeded, result.Outcome);
		Assert.IsEmpty(runner.Requests);
	}

	[TestMethod]
	public async Task ReadAsync_OfAShellThatExitsWithAFailure_ReportsFailedWithTheEndOfItsErrors()
	{
		ScriptedProcessRunner runner = Shell(
			environment: string.Empty,
			errors: "zsh: no such option\n.zshrc:12: command not found: nvm\n",
			result: Exited(1)
		);

		LoginShellEnvironmentResult result = await Reader(runner).ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.Failed, result.Outcome);
		Assert.IsEmpty(result.Variables);

		Assert.Contains("command not found: nvm", result.StandardError!);
	}

	[TestMethod]
	public async Task ReadAsync_OfAShellThatWritesNoEnvironment_ReportsFailed()
	{
		LoginShellEnvironmentResult result = await Reader(Shell(environment: string.Empty)).ReadAsync(Token);
		Assert.AreEqual(LoginShellEnvironmentOutcome.Failed, result.Outcome);
	}

	[TestMethod]
	public async Task ReadAsync_QuotesTheErrorsFromTheStartOfALine()
	{
		string errors = string.Concat(Enumerable.Range(0, 400).Select(line => $"line {line:D4}\n"));
		ScriptedProcessRunner runner = Shell(environment: string.Empty, errors, result: Exited(1));

		LoginShellEnvironmentResult result = await Reader(runner).ReadAsync(Token);

		Assert.IsTrue(result.StandardError!.Length <= 2048);
		Assert.IsTrue(result.StandardError.StartsWith("line ", StringComparison.Ordinal));
		Assert.IsTrue(result.StandardError.EndsWith("line 0399\n", StringComparison.Ordinal));
	}

	[TestMethod]
	public async Task ReadAsync_OfAShellThatDoesNotAnswerInTime_ReportsTimedOut()
	{
		ScriptedProcessRunner runner = Shell(environment: string.Empty, result: new ProcessRunResult { Outcome = ProcessRunOutcome.TimedOut });

		LoginShellEnvironmentResult result = await Reader(runner).ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.TimedOut, result.Outcome);
		Assert.IsEmpty(result.Variables);
	}

	[TestMethod]
	public async Task ReadAsync_OfAShellThatCannotBeStarted_ReportsFailedWithTheException()
	{
		var startFailure = new System.ComponentModel.Win32Exception("no /bin/sh");

		ScriptedProcessRunner runner = Shell(
			environment: string.Empty,
			result: new ProcessRunResult { Outcome = ProcessRunOutcome.StartFailed, Exception = startFailure }
		);

		LoginShellEnvironmentResult result = await Reader(runner).ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.Failed, result.Outcome);
		Assert.AreSame(startFailure, result.Exception);
	}

	[TestMethod]
	[DataRow(ProcessRunOutcome.Canceled)]
	[DataRow(ProcessRunOutcome.CanceledBeforeStart)]
	public async Task ReadAsync_OfACanceledRun_ReportsCanceled(ProcessRunOutcome outcome)
	{
		ScriptedProcessRunner runner = Shell(environment: string.Empty, result: new ProcessRunResult { Outcome = outcome });

		LoginShellEnvironmentResult result = await Reader(runner).ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	public async Task ReadAsync_CanceledBetweenTheRunAndTheFileRead_ReportsCanceledWithoutFaulting()
	{
		using var canceler = CancellationTokenSource.CreateLinkedTokenSource(Token);

		ScriptedProcessRunner runner = new(request =>
		{
			File.WriteAllText(request.EnvironmentVariables[EnvironmentFile], "PATH=/usr/bin\0");
			canceler.Cancel();

			return Exited(0);
		});

		LoginShellEnvironmentResult result = await Reader(runner).ReadAsync(canceler.Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.Canceled, result.Outcome);
		Assert.AreEqual("/bin/zsh", result.ShellPath);
		Assert.IsEmpty(result.Variables);
	}

	[TestMethod]
	public void IsNeeded_OnWindows_IsFalse()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The platform has login shells.");

		Assert.IsFalse(LoginShellEnvironmentReader.IsNeeded);
	}

	[TestMethod]
	public async Task ReadAsync_OnWindowsWithTheRealRunner_IsANoOp()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The platform has login shells.");

		LoginShellEnvironmentResult result = await new LoginShellEnvironmentReader().ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.NotNeeded, result.Outcome);
		Assert.IsEmpty(result.ApplyToCurrentProcess());
	}

	[TestMethod]
	public async Task ReadAsync_WithARealShellOnAUnixLikeHost_ReturnsItsPath()
	{
		if (OperatingSystem.IsWindows())
			Assert.Inconclusive("A real login shell needs a Unix-like host.");

		LoginShellProfile profile = LoginShellProfile.Current with
		{
			GetVariable = static name => name == "TERM" ? null : Environment.GetEnvironmentVariable(name),
		};

		LoginShellEnvironmentResult result = await new LoginShellEnvironmentReader(options: null, new ProcessRunner(), profile).ReadAsync(Token);

		Assert.AreEqual(LoginShellEnvironmentOutcome.Read, result.Outcome, result.StandardError);
		Assert.IsTrue(result.Variables.ContainsKey("PATH"));
	}
}

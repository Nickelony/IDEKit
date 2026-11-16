using System.IO;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the tool that the tasks of the sample run: what it finds in a folder and the two forms in which it prints it.
/// </summary>
[TestClass]
public sealed class FakeCompilerTests
{
	private static TemporaryDirectory CreateFolder()
	{
		var directory = new TemporaryDirectory("compiler-");

		Directory.CreateDirectory(Path.Combine(directory.Path, "lib"));
		Directory.CreateDirectory(Path.Combine(directory.Path, ".hidden"));

		File.WriteAllText(directory.GetFilePath("main.lua"), "local a = 1 -- TODO: tidy\nprnt(a)\nprint(a) -- FIXME and TODO\n");
		File.WriteAllText(Path.Combine(directory.Path, "lib", "util.lua"), "local u = {}   \nreturn u\n");
		File.WriteAllText(Path.Combine(directory.Path, ".hidden", "skipped.lua"), "-- TODO in a hidden folder\n");
		File.WriteAllText(directory.GetFilePath("notes.txt"), "TODO in another kind of file\n");

		return directory;
	}

	private static (int ExitCode, string[] Lines) Run(TemporaryDirectory directory, params string[] args)
	{
		var output = new StringWriter();
		int exitCode = FakeCompiler.Run(args, output, workingDirectory: directory.Path);

		return (exitCode, output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
	}

	[TestMethod]
	public void Check_PrintsOneLineForEachFindingAndTheCountsLast()
	{
		using TemporaryDirectory directory = CreateFolder();

		(int exitCode, string[] lines) = Run(directory, FakeCompiler.CheckMode, directory.Path);

		Assert.AreEqual(1, exitCode);

		Assert.AreSequenceEqual(
			[
				"main.lua(1,16): warning CHK0002: TODO left in the code",
				"main.lua(2,1): error CHK0003: 'prnt' is not defined, did you mean 'print'?",
				"main.lua(3,13): error CHK0001: FIXME must be resolved before release",
				"main.lua(3,23): warning CHK0002: TODO left in the code",
				"check: 2 errors and 2 warnings",
			],

			lines
		);
	}

	[TestMethod]
	public void Check_OneFile_ReadsOnlyThatFileAndNamesItRelativeToTheWorkingFolder()
	{
		using TemporaryDirectory directory = CreateFolder();

		(_, string[] clean) = Run(directory, FakeCompiler.CheckMode, Path.Combine("lib", "util.lua"));
		(_, string[] findings) = Run(directory, FakeCompiler.CheckMode, directory.GetFilePath("main.lua"));

		Assert.AreSequenceEqual(["check: 0 errors and 0 warnings"], clean);
		Assert.StartsWith("main.lua(1,16): warning", findings[0]);
		Assert.HasCount(5, findings);
	}

	[TestMethod]
	public void Check_ACleanFolder_ExitsWithZero()
	{
		using var directory = new TemporaryDirectory("compiler-");
		File.WriteAllText(directory.GetFilePath("main.lua"), "local a = 1\n");

		(int exitCode, string[] lines) = Run(directory, FakeCompiler.CheckMode, ".");

		Assert.AreEqual(0, exitCode);
		Assert.AreSequenceEqual(["check: 0 errors and 0 warnings"], lines);
	}

	[TestMethod]
	public void Lint_PrintsEachFileOnceWithAnIndentedLineForEachOfItsFindings()
	{
		using TemporaryDirectory directory = CreateFolder();

		(int exitCode, string[] lines) = Run(directory, FakeCompiler.LintMode, ".");

		Assert.AreEqual(0, exitCode);

		Assert.AreSequenceEqual(
			[
				"lib/util.lua",
				"  1:13  warning  Trailing whitespace  no-trailing-spaces",
				"main.lua",
				"  3:1  warning  Avoid print in library code  no-print",
				"lint: 0 errors and 2 warnings",
			],

			lines
		);
	}

	[TestMethod]
	public void Run_WithNoModeOrAMissingFile_PrintsWhyAndExitsWithTwo()
	{
		using TemporaryDirectory directory = CreateFolder();

		(int noMode, string[] usage) = Run(directory);
		(int missing, string[] error) = Run(directory, FakeCompiler.CheckMode, "missing.lua");

		Assert.AreEqual(2, noMode);
		Assert.StartsWith("usage:", usage.Single());
		Assert.AreEqual(2, missing);
		Assert.StartsWith("error: no such file or folder", error.Single());
	}

	[TestMethod]
	public void Watch_PrintsAPassBetweenABeginAndAnEndLineAndAnotherPassAfterAFileChanged()
	{
		using var directory = new TemporaryDirectory("compiler-");
		File.WriteAllText(directory.GetFilePath("main.lua"), "-- TODO: first\n");

		using var stop = new CancellationTokenSource();
		var output = new SignalingWriter(line => line.StartsWith("[watch] Found", StringComparison.Ordinal));

		Task<int> run = Task.Run(
			() => FakeCompiler.Run(args: [FakeCompiler.WatchMode, "."], output, workingDirectory: directory.Path, cancellationToken: stop.Token),
			TestContext.CancellationToken
		);

		Assert.IsTrue(output.WaitForEnds(1, TimeSpan.FromSeconds(20)), "The first pass did not end.");

		File.WriteAllText(directory.GetFilePath("main.lua"), "-- fixed\n-- and longer than before\n");

		Assert.IsTrue(output.WaitForEnds(2, TimeSpan.FromSeconds(20)), "The pass after the change did not end.");

		stop.Cancel();

		Assert.AreEqual(0, run.GetAwaiter().GetResult());

		Assert.AreSequenceEqual(
			[
				"[watch] Starting compilation...",
				"main.lua(1,4): warning CHK0002: TODO left in the code",
				"[watch] Found 0 errors and 1 warning. Watching for changes.",
				"[watch] Starting compilation...",
				"[watch] Found 0 errors and 0 warnings. Watching for changes.",
			],

			output.Lines
		);
	}

	public required TestContext TestContext { get; set; }

	/// <summary>A writer that keeps the lines written to it and says when the lines of an end have arrived.</summary>
	private sealed class SignalingWriter(Func<string, bool> isEnd) : StringWriter
	{
		private readonly object _gate = new();
		private readonly List<string> _lines = [];

		internal string[] Lines
		{
			get
			{
				lock (_gate)
					return [.. _lines];
			}
		}

		public override void WriteLine(string? value)
		{
			lock (_gate)
			{
				_lines.Add(value ?? string.Empty);
				Monitor.PulseAll(_gate);
			}
		}

		internal bool WaitForEnds(int count, TimeSpan timeout)
		{
			DateTime deadline = DateTime.UtcNow + timeout;

			lock (_gate)
			{
				while (_lines.Count(isEnd) < count)
				{
					TimeSpan left = deadline - DateTime.UtcNow;

					if (left <= TimeSpan.Zero || !Monitor.Wait(_gate, left))
						return _lines.Count(isEnd) >= count;
				}

				return true;
			}
		}
	}
}

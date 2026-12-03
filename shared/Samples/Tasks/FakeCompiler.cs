using System.Globalization;
using System.IO;
using System.Text;

namespace Nickelony.Samples;

/// <summary>
/// A tool that reads like a compiler, so the tasks of the sample have output to turn into problems.
/// </summary>
/// <remarks>
/// <para>
/// It checks the Lua files below a folder, or one file, and prints its findings in the forms of two kinds of tool.
/// The sample runs its own executable with <see cref="Argument"/>, so the tool needs no other program or shell.
/// The first argument after it is the mode and the second names the file or the folder:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <c>check</c> prints one line for each finding, as <c>file(line,column): severity CODE: message</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// <c>lint</c> prints the name of each file with findings once, and then an indented line for each of its findings,
/// as a style checker does.
/// </description>
/// </item>
/// <item>
/// <description>
/// <c>watch</c> prints the lines of <c>check</c> between a begin line and an end line, and again each time
/// a file changes, until it is stopped.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal static class FakeCompiler
{
	/// <summary>
	/// The argument that makes the executable of the sample act as this tool instead of opening a window.
	/// </summary>
	internal const string Argument = "--fake-compiler";

	internal const string CheckMode = "check";
	internal const string LintMode = "lint";
	internal const string WatchMode = "watch";

	private const int MaxLineCharacters = 100;

	private static readonly TimeSpan s_watchInterval = TimeSpan.FromMilliseconds(300);

	/// <summary>
	/// Finds the command that starts this tool, which is the executable of the sample, or the .NET host
	/// with the assembly of the sample.
	/// </summary>
	/// <returns>The command and the arguments that come before the mode.</returns>
	internal static (string Command, IReadOnlyList<string> Arguments) FindCommand()
	{
		string assemblyPath = typeof(FakeCompiler).Assembly.Location;
		string? processPath = Environment.ProcessPath;

		if (
			processPath is not null
			&& string.Equals(
				Path.GetFileNameWithoutExtension(processPath),
				Path.GetFileNameWithoutExtension(assemblyPath),
				StringComparison.OrdinalIgnoreCase
			)
		)
		{
			return (processPath, [Argument]);
		}

		// A test host or a run through the .NET host loads the assembly of the sample into another process, so the tool starts it through the host.
		return (Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet", [assemblyPath, Argument]);
	}

	/// <summary>
	/// Runs the tool as the process that a task started, writing to the standard output of the process.
	/// </summary>
	/// <param name="args">The mode and the file or folder to read, without <see cref="Argument"/>.</param>
	/// <returns>The exit code of the process.</returns>
	internal static int RunAsProcess(IReadOnlyList<string> args)
	{
		using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
		{
			AutoFlush = true,
		};

		return Run(args, output);
	}

	/// <summary>Runs the tool.</summary>
	/// <param name="args">The mode and the file or folder to read, without <see cref="Argument"/>.</param>
	/// <param name="output">Receives the output, each line flushed when it is written.</param>
	/// <param name="workingDirectory">
	/// The folder that a relative path of the arguments is relative to and that the names of the output
	/// are relative to.
	/// </param>
	/// <param name="cancellationToken">A token that ends the <c>watch</c> mode.</param>
	/// <returns>
	/// The exit code: 1 when a finding is an error, 2 when the arguments name no mode or no file, and 0 otherwise.
	/// </returns>
	internal static int Run(
		IReadOnlyList<string> args,
		TextWriter output,
		string? workingDirectory = null,
		CancellationToken cancellationToken = default
	)
	{
		if (args.Count < 2 || args[0] is not (CheckMode or LintMode or WatchMode))
		{
			Write(output, $"usage: {Argument} check|lint|watch <file or folder>");
			return 2;
		}

		string baseDirectory = workingDirectory ?? Environment.CurrentDirectory;
		string path = Path.GetFullPath(args[1], baseDirectory);

		if (!File.Exists(path) && !Directory.Exists(path))
		{
			Write(output, $"error: no such file or folder: {args[1]}");
			return 2;
		}

		switch (args[0])
		{
			case LintMode:
				return PrintReport(output, path, baseDirectory);

			case WatchMode:
				Watch(output, path, baseDirectory, cancellationToken);
				return 0;

			default:
				return PrintChecks(output, path, baseDirectory);
		}
	}

	private static int PrintChecks(TextWriter output, string path, string baseDirectory)
	{
		List<Finding> findings = Scan(path, baseDirectory, CheckLine);

		foreach (Finding finding in findings)
			Write(output, $"{finding.File}({finding.LineNumber},{finding.ColumnNumber}): {finding.Severity} {finding.Code}: {finding.Message}");

		Write(output, $"check: {Describe(findings)}");

		return findings.Any(static finding => finding.Severity == "error") ? 1 : 0;
	}

	private static int PrintReport(TextWriter output, string path, string baseDirectory)
	{
		List<Finding> findings = Scan(path, baseDirectory, LintLine);

		foreach (IGrouping<string, Finding> file in findings.GroupBy(static finding => finding.File))
		{
			Write(output, file.Key);

			foreach (Finding finding in file)
				Write(output, $"  {finding.LineNumber}:{finding.ColumnNumber}  {finding.Severity}  {finding.Message}  {finding.Code}");

			Write(output, string.Empty);
		}

		Write(output, $"lint: {Describe(findings)}");

		return findings.Any(static finding => finding.Severity == "error") ? 1 : 0;
	}

	// The first pass starts at once, and each later one starts after a file was added, removed or written, as a compiler in watch mode does.
	private static void Watch(TextWriter output, string path, string baseDirectory, CancellationToken cancellationToken)
	{
		string? seen = null;

		while (!cancellationToken.IsCancellationRequested)
		{
			string signature = Sign(path);

			if (signature != seen)
			{
				seen = signature;

				Write(output, "[watch] Starting compilation...");

				List<Finding> findings = Scan(path, baseDirectory, CheckLine);

				foreach (Finding finding in findings)
					Write(output, $"{finding.File}({finding.LineNumber},{finding.ColumnNumber}): {finding.Severity} {finding.Code}: {finding.Message}");

				Write(output, $"[watch] Found {Describe(findings)}. Watching for changes.");
			}

			cancellationToken.WaitHandle.WaitOne(s_watchInterval);
		}
	}

	private static string Sign(string path)
	{
		var signature = new StringBuilder();

		foreach (string file in FindFiles(path))
		{
			var info = new FileInfo(file);
			signature.Append(CultureInfo.InvariantCulture, $"{file}|{info.Length}|{info.LastWriteTimeUtc.Ticks};");
		}

		return signature.ToString();
	}

	private static List<Finding> Scan(string path, string baseDirectory, Func<string, int, string, IEnumerable<Finding>> readLine)
	{
		List<Finding> findings = [];

		foreach (string file in FindFiles(path))
		{
			string name = Path.GetRelativePath(baseDirectory, file).Replace('\\', '/');
			string[] lines = File.ReadAllLines(file);

			for (int index = 0; index < lines.Length; index++)
				findings.AddRange(readLine(name, index + 1, lines[index]));
		}

		return findings;
	}

	private static IEnumerable<string> FindFiles(string path)
	{
		if (File.Exists(path))
			return [path];

		return Directory
			.EnumerateFiles(path, "*.lua", SearchOption.AllDirectories)
			.Where(file => !Path.GetRelativePath(path, file).Split(Path.DirectorySeparatorChar).Any(static part => part.StartsWith('.')))
			.Order(StringComparer.Ordinal);
	}

	private static IEnumerable<Finding> CheckLine(string file, int lineNumber, string text)
	{
		if (text.IndexOf("FIXME", StringComparison.Ordinal) is var fixme and >= 0)
		{
			yield return new Finding(
				file,
				lineNumber,
				ColumnNumber: fixme + 1,
				Severity: "error",
				Code: "CHK0001",
				Message: "FIXME must be resolved before release"
			);
		}

		if (text.IndexOf("TODO", StringComparison.Ordinal) is var todo and >= 0)
			yield return new Finding(file, lineNumber, ColumnNumber: todo + 1, Severity: "warning", Code: "CHK0002", Message: "TODO left in the code");

		if (text.IndexOf("prnt(", StringComparison.Ordinal) is var typo and >= 0)
		{
			yield return new Finding(
				file,
				lineNumber,
				ColumnNumber: typo + 1,
				Severity: "error",
				Code: "CHK0003",
				Message: "'prnt' is not defined, did you mean 'print'?"
			);
		}
	}

	private static IEnumerable<Finding> LintLine(string file, int lineNumber, string text)
	{
		if (!text.TrimStart().StartsWith("--", StringComparison.Ordinal) && text.IndexOf("print(", StringComparison.Ordinal) is var print and >= 0)
			yield return new Finding(file, lineNumber, ColumnNumber: print + 1, Severity: "warning", Code: "no-print", Message: "Avoid print in library code");

		if (text.Length > MaxLineCharacters)
		{
			yield return new Finding(
				file,
				lineNumber,
				ColumnNumber: MaxLineCharacters + 1,
				Severity: "warning",
				Code: "max-line-length",
				Message: $"Line is {text.Length} characters, over the limit of {MaxLineCharacters}"
			);
		}

		if (text.TrimEnd().Length < text.Length)
		{
			yield return new Finding(
				file,
				lineNumber,
				ColumnNumber: text.TrimEnd().Length + 1,
				Severity: "warning",
				Code: "no-trailing-spaces",
				Message: "Trailing whitespace"
			);
		}
	}

	private static string Describe(List<Finding> findings)
	{
		int errors = findings.Count(static finding => finding.Severity == "error");
		int warnings = findings.Count - errors;

		return $"{errors} {(errors == 1 ? "error" : "errors")} and {warnings} {(warnings == 1 ? "warning" : "warnings")}";
	}

	private static void Write(TextWriter output, string line)
	{
		output.WriteLine(line);
		output.Flush();
	}

	private sealed record Finding(string File, int LineNumber, int ColumnNumber, string Severity, string Code, string Message);
}

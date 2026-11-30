using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Finds the descendants of a Linux or macOS process before it ends, and ends them after, because the operating system
/// gives an orphan to another parent as soon as its own parent exits and no tree walk reaches it then.
/// </summary>
/// <remarks>
/// A process is named by its identifier and its start time, so an identifier that the system gave to another process
/// in between is left alone. On Linux the snapshot reads <c>/proc</c>, and on macOS it reads the output of <c>ps</c>.
/// </remarks>
internal static class PosixProcessTree
{
	// The position of the start time among the fields that follow the name of the process in /proc/{pid}/stat, which the field
	// of the state opens.
	private const int StartTimeFieldIndex = 19;

	/// <summary>The identifiers and start times of the descendants of a process at this moment.</summary>
	/// <param name="rootProcessId">The identifier of the process whose descendants are listed.</param>
	/// <returns>The descendants, or an empty list when the platform cannot list them.</returns>
	internal static IReadOnlyList<DescendantEntry> SnapshotDescendants(int rootProcessId)
	{
		try
		{
			List<(int ProcessId, int ParentId, string StartToken)> all = OperatingSystem.IsLinux() ? ReadProc() : OperatingSystem.IsMacOS() ? ReadPs() : [];

			List<DescendantEntry> descendants = [];
			Queue<int> parents = new([rootProcessId]);

			while (parents.TryDequeue(out int parent))
			{
				foreach ((int processId, int parentId, string startToken) in all)
				{
					if (parentId == parent)
					{
						descendants.Add(new DescendantEntry(processId, startToken));
						parents.Enqueue(processId);
					}
				}
			}

			return descendants;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
		{
			// A snapshot that cannot be taken leaves the descendants to the tree walk of the process API.
			return [];
		}
	}

	/// <summary>Ends each process of the snapshot that is still the process it was, deepest first.</summary>
	/// <param name="entries">The processes that <see cref="SnapshotDescendants"/> listed.</param>
	internal static void End(IReadOnlyList<DescendantEntry> entries)
	{
		for (int i = entries.Count - 1; i >= 0; i--)
		{
			if (StartToken(entries[i].ProcessId) == entries[i].StartToken)
				_ = PosixStopInterop.TryEnd(entries[i].ProcessId);
		}
	}

	private static string StartToken(int processId)
	{
		try
		{
			if (OperatingSystem.IsLinux())
				return ParseStat(File.ReadAllText($"/proc/{processId.ToString(CultureInfo.InvariantCulture)}/stat"))?.StartToken ?? string.Empty;

			return OperatingSystem.IsMacOS() ? RunPs($"-o lstart= -p {processId.ToString(CultureInfo.InvariantCulture)}").Trim() : string.Empty;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
		{
			// The process is gone, which no start time matches.
			return string.Empty;
		}
	}

	private static List<(int ProcessId, int ParentId, string StartToken)> ReadProc()
	{
		List<(int ProcessId, int ParentId, string StartToken)> all = [];

		foreach (string directory in Directory.EnumerateDirectories("/proc"))
		{
			if (!int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out int processId))
				continue;

			try
			{
				if (ParseStat(File.ReadAllText(Path.Combine(directory, "stat"))) is { } stat)
					all.Add((processId, stat.ParentId, stat.StartToken));
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// The process ended while the listing ran.
			}
		}

		return all;
	}

	// The name of the process holds anything, so the fields are read after the last closing parenthesis.
	private static (int ParentId, string StartToken)? ParseStat(string stat)
	{
		int nameEnd = stat.LastIndexOf(')');

		if (nameEnd < 0)
			return null;

		string[] fields = stat[(nameEnd + 2)..].Split(' ');

		return fields.Length > StartTimeFieldIndex && int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out int parentId)
			? (parentId, fields[StartTimeFieldIndex])
			: null;
	}

	private static List<(int ProcessId, int ParentId, string StartToken)> ReadPs()
	{
		List<(int ProcessId, int ParentId, string StartToken)> all = [];

		foreach (string line in RunPs("-axo pid=,ppid=,lstart=").Split('\n', StringSplitOptions.RemoveEmptyEntries))
		{
			string[] parts = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

			if (
				parts.Length == 3
				&& int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int processId)
				&& int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int parentId)
			)
			{
				all.Add((processId, parentId, parts[2]));
			}
		}

		return all;
	}

	private static string RunPs(string arguments)
	{
		var startInfo = new ProcessStartInfo("ps", arguments) { RedirectStandardOutput = true, UseShellExecute = false };

		using Process ps = Process.Start(startInfo) ?? throw new InvalidOperationException("ps did not start.");

		string output = ps.StandardOutput.ReadToEnd();
		ps.WaitForExit();

		return output;
	}

	/// <summary>A process of a snapshot.</summary>
	/// <param name="ProcessId">The operating-system process identifier.</param>
	/// <param name="StartToken">The start time of the process as the system reports it, which tells the process from a later one with the same identifier.</param>
	internal readonly record struct DescendantEntry(int ProcessId, string StartToken);
}

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Finds the descendants of a Linux or macOS process before it ends, and ends them after, because the operating system
/// gives an orphan to another parent as soon as its own parent exits and no tree walk reaches it then.
/// </summary>
/// <remarks>
/// <para>
/// A process is named by its identifier and its start time, so an identifier that the system gave to another process
/// in between is left alone. On Linux the table of processes is read from <c>/proc</c>, and on macOS from <c>ps</c>, which the
/// stop calls once for its listing and the end calls up to four times. The call sets <c>LC_ALL</c> to <c>C</c> and <c>TZ</c> to
/// <c>UTC</c>; whether <c>ps</c> honors <c>TZ</c> for the start time is unverified, so the order of two start times can still
/// turn at the end of daylight saving time.
/// </para>
/// <para>
/// The listing is taken once, when the stop is requested, so a child that the process forks later and leaves behind is not
/// listed.
/// </para>
/// <para>
/// The end follows the tree kill of the process API of .NET on Unix: it stops each process that is still the same,
/// parents first, lists the descendants again for the children that were forked in the meantime, and only then kills them
/// all, so a parent that is still running cannot start a new child behind the kill. The path has not run on Linux or macOS,
/// so it is untested there.
/// </para>
/// </remarks>
internal static class PosixProcessTree
{
	// The position of the start time among the fields that follow the name of the process in /proc/{pid}/stat, which the field
	// of the state opens.
	private const int StartTimeFieldIndex = 19;

	// The descendants that appear after the first stop come from a new listing; a few rounds find the children of the children.
	private const int MaxRelistRounds = 3;

	/// <summary>The identifiers and start times of the descendants of a process at this moment, parents first.</summary>
	/// <param name="rootProcessId">The identifier of the process whose descendants are listed.</param>
	/// <returns>The descendants, or an empty list when the platform cannot list them.</returns>
	internal static IReadOnlyList<DescendantEntry> SnapshotDescendants(int rootProcessId)
	{
		try
		{
			List<TableRow> table = ReadTable();
			long? rootStart = table.Where(row => row.ProcessId == rootProcessId).Select(row => StartOrder(row.StartToken)).FirstOrDefault();

			return [.. Descendants(table, [rootProcessId], visited: [rootProcessId], rootStart)];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
		{
			// A snapshot that cannot be taken leaves the descendants to the tree walk of the process API.
			return [];
		}
	}

	/// <summary>Ends each process of the snapshot that is still the process it was, and the children it has forked since.</summary>
	/// <param name="entries">The processes that <see cref="SnapshotDescendants"/> listed.</param>
	internal static void End(IReadOnlyList<DescendantEntry> entries)
	{
		if (entries.Count == 0)
			return;

		// Every process that is stopped is ended in the finally, whatever fails after the first stop, because a stopped process that
		// nothing ends stays stopped with its pipes, files and locks.
		List<DescendantEntry> targets = [];

		try
		{
			Dictionary<int, TableRow> table = ReadTable().ToDictionary(row => row.ProcessId);

			// Only a process that took the stop is ended later: a stop that failed means the process has gone, or that its identifier is
			// another process now.
			foreach (DescendantEntry entry in entries.Where(candidate => table.TryGetValue(candidate.ProcessId, out TableRow row) && row.StartToken == candidate.StartToken))
			{
				if (PosixStopInterop.TryPause(entry.ProcessId))
					targets.Add(entry);
			}

			for (int round = 0; round < MaxRelistRounds; round++)
			{
				HashSet<int> known = [.. targets.Select(entry => entry.ProcessId)];
				bool pausedAny = false;

				foreach (DescendantEntry entry in Descendants(ReadTable(), known, [.. known], minimumStart: null))
				{
					if (!PosixStopInterop.TryPause(entry.ProcessId))
						continue;

					targets.Add(entry);
					pausedAny = true;
				}

				if (!pausedAny)
					break;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
		{
			// A listing that fails ends the rounds, and the processes found so far are ended below.
		}
		finally
		{
			for (int i = targets.Count - 1; i >= 0; i--)
				_ = PosixStopInterop.TryEnd(targets[i].ProcessId);
		}
	}

	// The walk keeps the identifiers it has seen, because a read of /proc is not atomic and an identifier that was reused can close a
	// cycle. A process that started before the root cannot be its descendant, which is how a reused identifier shows.
	private static List<DescendantEntry> Descendants(List<TableRow> table, IEnumerable<int> roots, HashSet<int> visited, long? minimumStart)
	{
		ILookup<int, TableRow> children = table.ToLookup(row => row.ParentId);

		List<DescendantEntry> descendants = [];
		Queue<int> parents = new(roots);

		while (parents.TryDequeue(out int parent))
		{
			foreach (TableRow child in children[parent])
			{
				if (!visited.Add(child.ProcessId))
					continue;

				if (minimumStart is { } minimum && StartOrder(child.StartToken) is { } start && start < minimum)
					continue;

				descendants.Add(new DescendantEntry(child.ProcessId, child.StartToken));
				parents.Enqueue(child.ProcessId);
			}
		}

		return descendants;
	}

	// The start time as a number that orders two processes: the clock ticks since boot of /proc on Linux, and the ticks of the date that
	// ps prints on macOS. A time that is in neither form has no order.
	private static long? StartOrder(string token)
	{
		if (long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out long ticks))
			return ticks;

		return DateTime.TryParseExact(token, "ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date) ? date.Ticks : null;
	}

	private static List<TableRow> ReadTable()
	{
		if (OperatingSystem.IsLinux())
			return ReadProc();

		return OperatingSystem.IsMacOS() ? ReadPs() : [];
	}

	private static List<TableRow> ReadProc()
	{
		List<TableRow> table = [];

		foreach (string directory in Directory.EnumerateDirectories("/proc"))
		{
			if (!int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out int processId))
				continue;

			try
			{
				if (ParseStat(File.ReadAllText(Path.Combine(directory, "stat"))) is { } stat)
					table.Add(new TableRow(processId, stat.ParentId, stat.StartToken));
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// The process ended while the listing ran.
			}
		}

		return table;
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

	private static List<TableRow> ReadPs()
	{
		var startInfo = new ProcessStartInfo("ps", "-axo pid=,ppid=,lstart=") { RedirectStandardOutput = true, UseShellExecute = false };

		// The C locale prints the date in the form that StartOrder reads, and a UTC clock keeps the order of two times from turning at the
		// end of daylight saving time, where ps honors TZ.
		startInfo.Environment["LC_ALL"] = "C";
		startInfo.Environment["TZ"] = "UTC";

		using Process ps = Process.Start(startInfo) ?? throw new InvalidOperationException("ps did not start.");

		string output = ps.StandardOutput.ReadToEnd();
		ps.WaitForExit();

		List<TableRow> table = [];

		foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
		{
			string[] parts = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

			if (
				parts.Length == 3
				&& int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int processId)
				&& int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int parentId)
			)
			{
				// The day of the month is padded with a space, which two of them must not tell apart.
				table.Add(new TableRow(processId, parentId, string.Join(' ', parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries))));
			}
		}

		return table;
	}

	/// <summary>A process of a snapshot.</summary>
	/// <param name="ProcessId">The operating-system process identifier.</param>
	/// <param name="StartToken">The start time of the process as the system reports it, which tells it from a later process with its identifier.</param>
	internal readonly record struct DescendantEntry(int ProcessId, string StartToken);

	private readonly record struct TableRow(int ProcessId, int ParentId, string StartToken);
}

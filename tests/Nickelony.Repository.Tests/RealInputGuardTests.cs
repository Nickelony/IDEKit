using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// No test moves or clicks the real cursor or presses a real key, so a test run never takes the pointer from the person
/// at the desktop. A test raises routed events and hands the code under test a scripted position instead.
/// </summary>
/// <remarks>
/// The guard reads each <c>.cs</c> and <c>.md</c> file below <c>tests/</c>. The names of the calls are built from parts,
/// so this file does not match its own rule.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class RealInputGuardTests
{
	private const string Guard = nameof(RealInputGuardTests);

	// A call that moves the cursor or injects mouse or key input, or an assignment to the position of the forms cursor.
	private static readonly Regex s_realInput = new(
		@"\b(" + string.Join("|", "Set" + "CursorPos", "mouse" + "_event", "Send" + "Input", "keybd" + "_event") + @")\b"
			+ @"|\bCursor\.Position\s*=(?!=)",
		RegexOptions.CultureInvariant
	);

	// A file that names a real-input call without calling it, keyed by its path.
	private static readonly AllowList s_files = new(
		"files that name a real-input call",

		(
			"tests/TestSupport/README.md",
			"The readme states the rule and names the calls that no test makes."
		)
	);

	[TestMethod]
	public void NoFileBelowTestsCallsARealInputApi()
	{
		string root = RepositoryPaths.Root();
		List<string> violations = [];
		int files = 0;

		foreach (string file in new[] { "*.cs", "*.md" }.SelectMany(pattern => RepositoryModel.EnumerateFiles(RepositoryPaths.Below("tests"), pattern)))
		{
			files++;

			string path = Path.GetRelativePath(root, file).Replace('\\', '/');
			string[] lines = File.ReadAllLines(file);

			for (int index = 0; index < lines.Length; index++)
			{
				Match match = s_realInput.Match(lines[index]);

				if (match.Success && !s_files.Allows(path))
				{
					violations.Add(
						$"{path}({index + 1}): '{match.Value}' moves the real cursor or sends real input. "
							+ "Raise the routed event on the element and script the position instead."
					);
				}
			}
		}

		Assert.IsGreaterThan(0, files, "The guard found no file below 'tests', so it checks nothing. If the folder was renamed, update its name in the guard.");

		violations.AddRange(s_files.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Real input in tests:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[DataRow("Set" + "CursorPos(10, 20);", true)]
	[DataRow("static extern bool Set" + "CursorPos(int x, int y);", true)]
	[DataRow("mouse" + "_event(0x0002, 0, 0, 0, 0);", true)]
	[DataRow("Send" + "Input(1, inputs, size);", true)]
	[DataRow("keybd" + "_event(0x41, 0, 0, 0);", true)]
	[DataRow("Cursor.Pos" + "ition = new Point(1, 2);", true)]
	[DataRow("var position = Cursor.Position;", false)]
	[DataRow("if (Cursor.Position == origin) { }", false)]
	[DataRow("TestSend" + "InputHelper();", false)]
	[DataRow("GetCursorPos(out var position);", false)]
	[TestMethod]
	public void Pattern_MatchesACallAndLetsAReadThrough(string line, bool matches) =>
		Assert.AreEqual(matches, s_realInput.IsMatch(line), line);
}

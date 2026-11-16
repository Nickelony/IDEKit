using System.Globalization;
using System.Text;
using Lua;
using Lua.Standard;

namespace Nickelony.Toolkit.Commands.Mcp.Lua.Tests;

/// <summary>
/// Compares the pattern functions that the tool installs with the ones of the interpreter on a corpus
/// of subjects and patterns, so the replacement keeps the results and the failures that a script already relies on.
/// </summary>
[TestClass]
public sealed class LuaPatternParityTests
{
	private const int MaxCharacters = 1 << 20;

	private const int MaxReportedDifferences = 12;

	private static readonly string[] s_subjects =
	[
		"",
		"a",
		"hello world",
		"  trim me  ",
		"key=value; other = thing",
		"2024-05-17T10:30:00Z",
		"f(a(b)c)d(e)",
		"THE (quick) fox",
		"one,two,,three",
		"aaa",
		"abcabcabc",
		"x = 10\ny = 20\n",
		"%d and %s",
		"a.b.c",
		"[brackets] and ]odd[",
		"tab\there",
	];

	private static readonly string[] s_patterns =
	[
		"",
		"a",
		"a*",
		"a+",
		"a-",
		"a?",
		".",
		".*",
		".-",
		"(.-)",
		"^a",
		"^$",
		"$",
		"o$",
		"%s+",
		"^%s*(.-)%s*$",
		"%w+",
		"(%w+)=(%w+)",
		"(%w+)%s*=%s*(%w+)",
		"%d+",
		"%d%d%d%d%-%d%d",
		"%u+",
		"%l+",
		"%a+",
		"%p",
		"%x+",
		"[abc]+",
		"[^abc]+",
		"[a-c]+",
		"[%w_]+",
		"[%]]",
		"[]]",
		"[a-]",
		"%b()",
		"%((.-)%)",
		"%f[%w]%w+",
		"%f[%a]%a+%f[%A]",
		"()",
		"()a()",
		"(a)(b)(c)",
		"(a*)",
		"(a*(.))",
		"((a)(b))",
		"(.)%1",
		"(a)(b)%2%1",
		"[^,]+",
		",",
		"%.",
		"%%",
		"%[",
		"(",
		")",
		"%",
		"[a",
		"%b",
		"%f",
		"(()",
		"%1",
		"(a)%2",
		"a**",
		"[a-%]",
		"%g+",
		"%c",
		"%S+",
		"%W+",
		"%D+",
		".-b",
		"a.-b",
		"^(.-)=",
		"a?b?c?",
	];

	public TestContext TestContext { get; set; } = null!;

	private static LuaState Create(bool isBounded)
	{
		var state = LuaState.Create();

		state.OpenBasicLibrary();
		state.OpenStringLibrary();
		state.OpenTableLibrary();

		if (isBounded)
			LuaPatternInstaller.Install(state, MaxCharacters);

		return state;
	}

	private static string Describe(LuaValue value)
	{
		return value.Type switch
		{
			LuaValueType.Nil => "nil",
			LuaValueType.String => "'" + value.Read<string>() + "'",
			LuaValueType.Table => "table",
			_ => value.ToString(),
		};
	}

	private static async Task<string> RunAsync(LuaState state, string script, string source, string pattern)
	{
		state.Environment[new LuaValue("s")] = new LuaValue(source);
		state.Environment[new LuaValue("p")] = new LuaValue(pattern);

		try
		{
			LuaValue[] results = await state.DoStringAsync(script);
			return string.Join(" | ", results.Select(Describe));
		}
		catch (LuaRuntimeException)
		{
			return "error";
		}
	}

	private async Task AssertParityAsync(string script)
	{
		LuaState original = Create(isBounded: false);
		LuaState bounded = Create(isBounded: true);

		var differences = new StringBuilder();

		int compared = 0;
		int differenceCount = 0;

		foreach (string source in s_subjects)
		{
			foreach (string pattern in s_patterns)
			{
				string expected = await RunAsync(state: original, script, source, pattern);
				string actual = await RunAsync(state: bounded, script, source, pattern);

				compared++;

				if (expected != actual && differenceCount++ < MaxReportedDifferences)
					differences.AppendLine(CultureInfo.InvariantCulture, $"s='{source}' p='{pattern}': interpreter {expected} / installed {actual}");
			}
		}

		TestContext.WriteLine($"{compared} cases compared");
		Assert.AreEqual(string.Empty, differences.ToString(), $"{differenceCount} of {compared} cases differ for {script}");
	}

	[TestMethod]
	public Task Find_AgreesWithTheInterpreter() => AssertParityAsync("return string.find(s, p)");

	[TestMethod]
	public Task Find_FromAStartPosition_AgreesWithTheInterpreter() =>
		AssertParityAsync("return string.find(s, p, 3), string.find(s, p, -3), string.find(s, p, 0), string.find(s, p, 100)");

	[TestMethod]
	public Task FindPlain_AgreesWithTheInterpreter() => AssertParityAsync("return string.find(s, p, 1, true), string.find(s, p, 4, true)");

	[TestMethod]
	public Task Match_AgreesWithTheInterpreter() => AssertParityAsync("return string.match(s, p)");

	[TestMethod]
	public Task Match_FromAStartPosition_AgreesWithTheInterpreter() => AssertParityAsync("return string.match(s, p, 2), string.match(s, p, -2)");

	[TestMethod]
	public Task MethodCall_AgreesWithTheInterpreter() => AssertParityAsync("return s:find(p), s:match(p)");

	[TestMethod]
	public Task GMatch_AgreesWithTheInterpreter()
	{
		return AssertParityAsync(
			"local out = {} local n = 0 for a, b in string.gmatch(s, p) do n = n + 1 out[#out + 1] = tostring(a) .. '/' .. tostring(b) if n > 50 then break end end return n, table.concat(out, ';')"
		);
	}

	[TestMethod]
	public Task GSub_WithAStringReplacement_AgreesWithTheInterpreter() =>
		AssertParityAsync("return string.gsub(s, p, '<%0>'), string.gsub(s, p, '[%1]'), string.gsub(s, p, '%%'), string.gsub(s, p, '', 2)");

	[TestMethod]
	public Task GSub_WithATableReplacement_AgreesWithTheInterpreter() =>
		AssertParityAsync("return string.gsub(s, p, { a = 'A', b = false, ['hello'] = 'HI', [1] = 'one' })");

	[TestMethod]
	public Task GSub_WithAFunctionReplacement_AgreesWithTheInterpreter()
	{
		return AssertParityAsync(
			"return string.gsub(s, p, function(a, b) if a == nil then return nil end if type(a) == 'number' then return false end return '(' .. a .. ')' end)"
		);
	}

	[TestMethod]
	public Task GSub_WithACaptureThatDoesNotExist_AgreesWithTheInterpreter() => AssertParityAsync("return string.gsub(s, p, '%2')");

	[TestMethod]
	public Task GSub_WithABadEscape_AgreesWithTheInterpreter() => AssertParityAsync("return string.gsub(s, p, '%x')");

	[TestMethod]
	public Task GSub_WithAFunctionThatAnswersATable_AgreesWithTheInterpreter() =>
		AssertParityAsync("return string.gsub(s, p, function() return {} end)");

	[TestMethod]
	public Task GSub_AnAnchoredPattern_AgreesWithTheInterpreter() =>
		AssertParityAsync("return string.gsub(s, '^' .. p, 'X'), string.gsub(s, p .. '$', 'X')");

	[TestMethod]
	public async Task GSub_WithoutAReplacement_FailsWhereverTheInterpreterFails_AndAlsoWhenNothingMatches()
	{
		LuaState original = Create(isBounded: false);
		LuaState bounded = Create(isBounded: true);

		foreach (string source in s_subjects)
		{
			foreach (string pattern in s_patterns)
			{
				string expected = await RunAsync(state: original, script: "return string.gsub(s, p, nil)", source, pattern);
				string actual = await RunAsync(state: bounded, script: "return string.gsub(s, p, nil)", source, pattern);

				Assert.AreEqual("error", actual, $"s='{source}' p='{pattern}' where the interpreter answers {expected}");
			}
		}
	}

	[TestMethod]
	[DataRow("a")]
	[DataRow("c")]
	[DataRow("d")]
	[DataRow("g")]
	[DataRow("l")]
	[DataRow("p")]
	[DataRow("s")]
	[DataRow("u")]
	[DataRow("w")]
	[DataRow("x")]
	[DataRow("A")]
	[DataRow("S")]
	public async Task Class_MatchesTheSameCodeUnitsAsTheInterpreter(string letter)
	{
		var everyUnit = new StringBuilder();

		for (int unit = 0; unit < 65536; unit++)
			everyUnit.Append((char)unit);

		const string Script =
			"local out = {} for first, last in string.gmatch(s, '()%' .. p .. '+()') do out[#out + 1] = first .. '-' .. last end return table.concat(out, ',')";

		string expected = await RunAsync(state: Create(isBounded: false), Script, source: everyUnit.ToString(), pattern: letter);
		string actual = await RunAsync(state: Create(isBounded: true), Script, source: everyUnit.ToString(), pattern: letter);

		Assert.AreNotEqual("error", expected);
		Assert.AreEqual(expected, actual, $"the runs of code units that %{letter} matches differ");
	}

	[TestMethod]
	public async Task Classes_OfNonAsciiText_AgreeWithTheInterpreter()
	{
		// Code units written as numbers keep this file ASCII: accented letters, an Arabic-Indic digit, a no-break space, a sharp s, CJK and a dash.
		int[][] subjectUnits =
		[
			[0x68, 0xE9, 0x6C, 0x6C, 0x6F],
			[0xC9, 0x43, 0x4F, 0x4C, 0x45],
			[0x663],
			[0x6E, 0x61, 0xEF, 0x76, 0x65, 0x20, 0x63, 0x61, 0x66, 0xE9],
			[0x61, 0xA0, 0x62],
			[0xDF],
			[0x4E2D, 0x6587],
			[0x61, 0x2014, 0x62],
		];

		string[] patterns =
		[
			"%a+",
			"%w+",
			"%l+",
			"%u+",
			"%d",
			"%s",
			"%p",
			"%g+",
			"[%a]+",
			"[a-z]+",
			"%x+",
			"[" + (char)0xE0 + "-" + (char)0xFF + "]+",
			((char)0xE9).ToString(),
		];

		LuaState original = Create(isBounded: false);
		LuaState bounded = Create(isBounded: true);

		foreach (int[] units in subjectUnits)
		{
			string source = new([.. units.Select(unit => (char)unit)]);

			foreach (string pattern in patterns)
			{
				string expected = await RunAsync(state: original, script: "return string.match(s, p)", source, pattern);
				string actual = await RunAsync(state: bounded, script: "return string.match(s, p)", source, pattern);

				Assert.AreEqual(
					expected,
					actual,
					$"s={string.Join(' ', units.Select(unit => unit.ToString("X4", CultureInfo.InvariantCulture)))} p='{pattern}'"
				);
			}
		}
	}
}

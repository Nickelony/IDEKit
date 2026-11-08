using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandRunRequestTextTests
{
	private static JsonElement Parse(string json)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.Clone();
	}

	[TestMethod]
	public void ToString_NoArguments_IsTheIdAlone()
	{
		Assert.AreEqual("rooms.rotate", new CommandRunRequest("rooms.rotate").ToString());
		Assert.AreEqual("rooms.rotate", new CommandRunRequest("rooms.rotate", default(JsonElement)).ToString());
	}

	[TestMethod]
	public void ToString_Arguments_IsTheIdASpaceAndTheCompactJson()
	{
		var request = CommandRunRequest.Create("rooms.rotate", new TestCommands.RotateRoomsArguments(-1, [12, 13]));
		Assert.AreEqual("""rooms.rotate {"quarterTurns":-1,"rooms":[12,13]}""", request.ToString());
	}

	[TestMethod]
	public void ToString_ArgumentsFromIndentedJson_AreCompact()
	{
		var request = new CommandRunRequest("rooms.rotate", Parse("{\r\n  \"quarterTurns\" : 1,\r\n  \"rooms\" : [ 2,\r\n 3 ]\r\n}"));
		Assert.AreEqual("""rooms.rotate {"quarterTurns":1,"rooms":[2,3]}""", request.ToString());
	}

	[TestMethod]
	public void ToString_EmptyAndNullArguments_PrintAsGiven()
	{
		Assert.AreEqual("rooms.rotate {}", new CommandRunRequest("rooms.rotate", Parse("{}")).ToString());
		Assert.AreEqual("rooms.rotate null", new CommandRunRequest("rooms.rotate", Parse("null")).ToString());
	}

	[TestMethod]
	public void ToString_AStringWithEveryKindOfLineBreakAndNonAsciiCharacter_PrintsOneLineOfAscii()
	{
		string text =
			"line1\nline2\r\nline3\ttab \"quoted\" back\\slash Poki"
			+ (char)0xF3
			+ "j "
			+ (char)0x2028
			+ " "
			+ (char)0x2029
			+ " "
			+ (char)0x85
			+ " "
			+ (char)0x7F
			+ " "
			+ char.ConvertFromUtf32(0x1F600)
			+ " end";

		var request = CommandRunRequest.Create("notes.add", new NoteArguments(text));

		string printed = request.ToString();

		Assert.IsTrue(printed.All(character => character is >= ' ' and <= '~'), "Every character of the text form is printable ASCII: " + printed);
		Assert.AreEqual(1, printed.Split('\n').Length, "The text form holds no line break.");
		Assert.IsTrue(CommandRunRequest.TryParse(printed, out CommandRunRequest? parsed, out _));
		Assert.AreEqual(text, parsed.Arguments?.GetProperty("text").GetString());
	}

	[TestMethod]
	[DataRow("plain")]
	[DataRow("with spaces  and   runs")]
	[DataRow("with \"quotes\" and 'apostrophes'")]
	[DataRow("two\nlines")]
	[DataRow("crlf\r\nlines\r\n")]
	[DataRow("braces } { and ] [ and , :")]
	[DataRow("trailing space ")]
	[DataRow(" leading space")]
	[DataRow("")]
	[DataRow("rooms.rotate {\"nested\":1}")]
	public void RoundTrip_AStringArgument_ComesBackExactlyAndEqual(string text)
	{
		var request = CommandRunRequest.Create("notes.add", new NoteArguments(text));

		Assert.IsTrue(CommandRunRequest.TryParse(request.ToString(), out CommandRunRequest? parsed, out string? error), error);
		Assert.AreEqual(request, parsed);
		Assert.AreEqual(text, parsed.Arguments?.GetProperty("text").GetString());
		Assert.AreEqual(request.ToString(), parsed.ToString());
	}

	[TestMethod]
	public void RoundTrip_NestedValues_ComeBackEqual()
	{
		string[] arguments =
		[
			"""{"a":{"b":{"c":[1,2,{"d":null}]}},"e":[[],[[]],{}],"f":true,"g":false,"h":null}""",
			"""{"n":[0,-1,1.5,1e3,12345678901234567890,0.1]}""",
			"""{"s":"\u0000\u001f"}""",
			"[1,2,3]",
			"\"text\"",
			"42",
			"null",
			"{}",
		];

		foreach (string json in arguments)
		{
			var request = new CommandRunRequest("view.set", Parse(json));

			Assert.IsTrue(CommandRunRequest.TryParse(request.ToString(), out CommandRunRequest? parsed, out string? error), $"{json}: {error}");
			Assert.AreEqual(request, parsed, json);
			Assert.AreEqual(request.ToString(), parsed.ToString(), json);
		}
	}

	[TestMethod]
	public void RoundTrip_NoArguments_ComesBackWithNoArguments()
	{
		var request = new CommandRunRequest("rooms.rotateClockwise");

		Assert.IsTrue(CommandRunRequest.TryParse(request.ToString(), out CommandRunRequest? parsed, out _));
		Assert.IsNull(parsed.Arguments);
		Assert.AreEqual(request, parsed);
	}

	[TestMethod]
	[DataRow("rooms.rotate", "rooms.rotate", null)]
	[DataRow("  rooms.rotate  ", "rooms.rotate", null)]
	[DataRow("\trooms.rotate\t", "rooms.rotate", null)]
	[DataRow("rooms.rotate\r\n", "rooms.rotate", null)]
	[DataRow("rooms.rotate {\"a\":1}", "rooms.rotate", "{\"a\":1}")]
	[DataRow("rooms.rotate    {\"a\":1}", "rooms.rotate", "{\"a\":1}")]
	[DataRow("rooms.rotate\t{\"a\":1}", "rooms.rotate", "{\"a\":1}")]
	[DataRow("rooms.rotate { \"a\" : 1 , \"b\" : [ 1 , 2 ] }", "rooms.rotate", "{\"a\":1,\"b\":[1,2]}")]
	[DataRow("rooms.rotate [1,2]", "rooms.rotate", "[1,2]")]
	[DataRow("rooms.rotate 5", "rooms.rotate", "5")]
	[DataRow("rooms.rotate \"x y\"", "rooms.rotate", "\"x y\"")]
	[DataRow("rooms.rotate null", "rooms.rotate", "null")]
	[DataRow("Rooms.Rotate-2:x/y {}", "Rooms.Rotate-2:x/y", "{}")]
	public void TryParse_TypedText_ReadsTheIdAndTheArguments(string text, string id, string? compactArguments)
	{
		Assert.IsTrue(CommandRunRequest.TryParse(text, out CommandRunRequest? request, out string? error), error);
		Assert.IsNull(error);
		Assert.AreEqual(id, request.CommandId);
		Assert.AreEqual(compactArguments, request.Arguments is { } arguments ? JsonSerializer.Serialize(arguments) : null);
	}

	[TestMethod]
	[DataRow(null, DisplayName = "null")]
	[DataRow("", DisplayName = "empty")]
	[DataRow("   ", DisplayName = "spaces")]
	[DataRow("\t\r\n", DisplayName = "only white space")]
	[DataRow("rooms.rotate {", DisplayName = "an unclosed object")]
	[DataRow("rooms.rotate {\"a\":}", DisplayName = "a missing value")]
	[DataRow("rooms.rotate {\"a\":1,}", DisplayName = "a trailing comma")]
	[DataRow("rooms.rotate {'a':1}", DisplayName = "single quotes")]
	[DataRow("rooms.rotate {a:1}", DisplayName = "an unquoted name")]
	[DataRow("rooms.rotate {\"a\":1} extra", DisplayName = "a trailing token")]
	[DataRow("rooms.rotate {\"a\":1}{\"b\":2}", DisplayName = "a second value")]
	[DataRow("rooms.rotate {\"a\":1} }", DisplayName = "a trailing bracket")]
	[DataRow("rooms.rotate extra", DisplayName = "arguments that are no JSON")]
	[DataRow("rooms rotate {}", DisplayName = "whitespace in the id")]
	[DataRow("rooms\u0007rotate {}", DisplayName = "a control character in the id")]
	[DataRow("rooms.rotate\u007f", DisplayName = "a control character at the end of an id with no arguments")]
	[DataRow("rooms.rotate /* note */ {}", DisplayName = "a comment")]
	[DataRow("rooms.rotate {\"a\":1} // note", DisplayName = "a line comment")]
	[DataRow("rooms.rotate {\"a\":\n1}", DisplayName = "a line break in the arguments")]
	[DataRow("rooms.rotate\n{}", DisplayName = "the arguments on a second line")]
	[DataRow("rooms.rotate\r{}", DisplayName = "a carriage return")]
	[DataRow("first\nsecond", DisplayName = "two lines")]
	[DataRow("rooms.rotate {\"a\":\"line\nbreak\"}", DisplayName = "a raw line break in a string")]
	public void TryParse_TextNoRequestPrintsAs_FailsWithASentenceAndNoException(string? text)
	{
		bool parsed = CommandRunRequest.TryParse(text, out CommandRunRequest? request, out string? error);

		Assert.IsFalse(parsed);
		Assert.IsNull(request);
		Assert.IsFalse(string.IsNullOrWhiteSpace(error));
	}

	[TestMethod]
	public void TryParse_NestingPastTheDepthLimit_FailsWithASentence()
	{
		string deep = new('[', 100);

		Assert.IsFalse(CommandRunRequest.TryParse($"rooms.rotate {deep}{new string(']', 100)}", out CommandRunRequest? request, out string? error));
		Assert.IsNull(request);
		Assert.IsFalse(string.IsNullOrWhiteSpace(error));
	}

	[TestMethod]
	public void TryParse_BadArguments_NameTheIdAndTheJsonProblem()
	{
		Assert.IsFalse(CommandRunRequest.TryParse("""rooms.rotate {"a":1} extra""", out _, out string? error));
		Assert.IsNotNull(error);
		Assert.Contains("rooms.rotate", error);
		Assert.Contains("not valid JSON", error);
		Assert.DoesNotContain("LineNumber", error, "The position of the serializer names no column of the typed text.");
	}

	[TestMethod]
	public void TryParse_AMultiLineText_SaysTheTextFormIsOneLine()
	{
		Assert.IsFalse(CommandRunRequest.TryParse("rooms.rotate\n{}", out _, out string? error));
		Assert.IsNotNull(error);
		Assert.Contains("one line", error);
	}

	[TestMethod]
	public void TryParse_AnEmptyText_SaysSo()
	{
		Assert.IsFalse(CommandRunRequest.TryParse("  ", out _, out string? error));
		Assert.IsNotNull(error);
		Assert.Contains("empty", error);
	}

	[TestMethod]
	public void TryParse_ArgumentsThatAreNoObject_ParseAndTheRunnerRejectsThem()
	{
		Assert.IsTrue(CommandRunRequest.TryParse("rooms.rotate [1]", out CommandRunRequest? request, out _));
		Assert.AreEqual(JsonValueKind.Array, request.Arguments?.ValueKind);
	}

	[TestMethod]
	public void Constructor_AnIdWithWhitespace_Throws()
	{
		foreach (
			string id in new[]
			{
				"rooms rotate",
				"rooms\trotate",
				"rooms\nrotate",
				"rooms.rotate ",
				" rooms.rotate",
				"rooms" + (char)0x2028 + "rotate",
			}
		)
		{
			ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new CommandRunRequest(id), $"'{id}'");
			Assert.AreEqual("commandId", exception.ParamName);
		}
	}

	[TestMethod]
	public void Equals_RequestsThatPrintTheSame_AreEqualWhateverTheSourceWhiteSpace()
	{
		var compact = new CommandRunRequest("rooms.rotate", Parse("""{"quarterTurns":1,"rooms":[2,3]}"""));
		var indented = new CommandRunRequest("rooms.rotate", Parse("{ \"quarterTurns\" : 1,\n \"rooms\" : [ 2, 3 ] }"));

		Assert.AreEqual(compact, indented);
		Assert.IsTrue(compact == indented);
		Assert.IsFalse(compact != indented);
		Assert.AreEqual(compact.GetHashCode(), indented.GetHashCode());
		Assert.AreEqual(compact, compact with { });
	}

	[TestMethod]
	public void Equals_RequestsThatPrintDifferently_AreDifferent()
	{
		var request = new CommandRunRequest("rooms.rotate", Parse("""{"a":1,"b":2}"""));

		Assert.AreNotEqual(request, new CommandRunRequest("rooms.rotate", Parse("""{"b":2,"a":1}""")), "Member order is part of the text.");
		Assert.AreNotEqual(request, new CommandRunRequest("rooms.rotate", Parse("""{"a":1,"b":3}""")));
		Assert.AreNotEqual(request, new CommandRunRequest("rooms.move", Parse("""{"a":1,"b":2}""")));
		Assert.AreNotEqual(request, new CommandRunRequest("Rooms.Rotate", Parse("""{"a":1,"b":2}""")), "Ids compare ordinally.");
		Assert.AreNotEqual(new CommandRunRequest("rooms.rotate"), new CommandRunRequest("rooms.rotate", Parse("{}")));
		Assert.AreNotEqual(new CommandRunRequest("rooms.rotate"), new CommandRunRequest("rooms.rotate", Parse("null")));
		Assert.IsFalse(request.Equals(null));
	}

	private sealed record NoteArguments(string Text);
}

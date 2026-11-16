using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class CompletionResponseJsonConverterTests
{
	[TestMethod]
	public void Deserialize_AppliesItemDefaultsToItems()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": true,
			  "itemDefaults": {
			    "editRange": {
			      "insert": {
			        "start": { "line": 2, "character": 1 },
			        "end": { "line": 2, "character": 3 }
			      },
			      "replace": {
			        "start": { "line": 2, "character": 1 },
			        "end": { "line": 2, "character": 8 }
			      }
			    },
			    "insertTextFormat": 2,
			    "data": {
			      "origin": "defaults"
			    }
			  },
			  "items": [
			    {
			      "label": "call",
			      "textEditText": "call(${1:arg})"
			    },
			    {
			      "label": "warn"
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsTrue(response.IsIncomplete);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(2, response.Items);

		CompletionItemPayload firstItem = response.Items[0];

		Assert.AreEqual(InsertTextFormat.Snippet, firstItem.InsertTextFormat);
		Assert.IsInstanceOfType<CompletionInsertReplaceTextEditPayload>(firstItem.TextEdit);

		var firstEdit = (CompletionInsertReplaceTextEditPayload)firstItem.TextEdit;

		Assert.AreEqual("call(${1:arg})", firstEdit.NewText);
		Assert.AreEqual(2, firstEdit.Insert.Start.Line);
		Assert.AreEqual(1, firstEdit.Insert.Start.Character);
		Assert.AreEqual(8, firstEdit.Replace.End.Character);
		Assert.IsNotNull(firstItem.ExtensionData);
		Assert.IsTrue(firstItem.ExtensionData.TryGetValue("data", out JsonElement firstItemData));
		Assert.AreEqual("defaults", firstItemData.GetProperty("origin").GetString());

		CompletionItemPayload secondItem = response.Items[1];

		Assert.AreEqual(InsertTextFormat.Snippet, secondItem.InsertTextFormat);
		Assert.IsInstanceOfType<CompletionInsertReplaceTextEditPayload>(secondItem.TextEdit);
		Assert.AreEqual("warn", secondItem.TextEdit.NewText);
		Assert.IsNotNull(secondItem.ExtensionData);
		Assert.IsTrue(secondItem.ExtensionData.TryGetValue("data", out JsonElement secondItemData));
		Assert.AreEqual("defaults", secondItemData.GetProperty("origin").GetString());
	}

	[TestMethod]
	public void Deserialize_DefaultEditRangeUsesLabelInsteadOfInsertText()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": {
			    "editRange": {
			      "start": { "line": 0, "character": 0 },
			      "end": { "line": 0, "character": 4 }
			    }
			  },
			  "items": [
			    {
			      "label": "print",
			      "insertText": "print()"
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);

		CompletionItemPayload item = response.Items[0];

		Assert.IsInstanceOfType<CompletionRangeTextEditPayload>(item.TextEdit);
		Assert.AreEqual("print", item.TextEdit!.NewText);
		Assert.AreEqual("print()", item.InsertText);
	}

	[TestMethod]
	public void Deserialize_DefaultEditRangeWithAnEmptyTextEditText_KeepsTheEmptyTextInsteadOfTheLabel()
	{
		// The list item of an override as the Roslyn server sends it: the text of the edit is empty because the command of the resolved item
		// carries the whole change.
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{ "isIncomplete": true,
			  "itemDefaults": { "commitCharacters": [], "insertTextMode": 1,
			    "editRange": { "start": { "line": 8, "character": 13 }, "end": { "line": 8, "character": 13 } },
			    "data": { "ResultId": 0, "TextDocument": { "uri": "file:///C:/work/Derived.cs" } } },
			  "items": [ { "label": "Describe()", "kind": 2, "sortText": "0000Describe", "filterText": "Describe", "insertTextFormat": 1, "textEditText": "" } ] }
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);

		CompletionItemPayload item = Assert.ContainsSingle(response.Items);
		CompletionRangeTextEditPayload edit = Assert.IsInstanceOfType<CompletionRangeTextEditPayload>(item.TextEdit);

		Assert.AreEqual(string.Empty, edit.NewText);
		Assert.AreEqual(8, edit.Range.Start.Line);
		Assert.AreEqual(13, edit.Range.End.Character);
	}

	[TestMethod]
	public void Deserialize_DefaultEditRangeWithANullTextEditText_UsesTheLabel()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{ "isIncomplete": false,
			  "itemDefaults": { "editRange": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 2 } } },
			  "items": [ { "label": "print", "textEditText": null } ]
			}
			"""
		);

		Assert.IsNotNull(response?.Items);

		CompletionItemPayload item = Assert.ContainsSingle(response.Items);

		Assert.AreEqual("print", item.TextEdit!.NewText);
	}

	[TestMethod]
	public void Deserialize_WhenRootIsNotAnArrayOrObject_LogsWarningAndReturnsEmptyResponse()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		var options = new JsonSerializerOptions();
		options.Converters.Add(new CompletionResponseJsonConverter(logger));

		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>("5", options);

		Assert.IsNotNull(response);
		Assert.IsNull(response.Items);
		Assert.IsFalse(response.IsIncomplete);
		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void Deserialize_ParsesSortTextAndPreselectAsTypedFields()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": false,
			  "items": [
			    {
			      "label": "spawn",
			      "kind": 3,
			      "sortText": "0002",
			      "preselect": true
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);

		CompletionItemPayload item = response.Items[0];

		Assert.AreEqual("0002", item.SortText);
		Assert.AreEqual(CompletionItemKind.Function, item.Kind);
		Assert.IsTrue(item.Preselect);

		// The fields are modeled, so they must not fall back to extension data.
		if (item.ExtensionData is not null)
		{
			Assert.IsFalse(item.ExtensionData.ContainsKey("sortText"));
			Assert.IsFalse(item.ExtensionData.ContainsKey("preselect"));
		}
	}

	[TestMethod]
	public void Deserialize_UsesConverterInstanceLogger()
	{
		using var firstLogger = new RecordingLogger(LogLevel.Warning);
		using var secondLogger = new RecordingLogger(LogLevel.Warning);

		var firstOptions = new JsonSerializerOptions();
		firstOptions.Converters.Add(new CompletionResponseJsonConverter(firstLogger));

		var secondOptions = new JsonSerializerOptions();
		secondOptions.Converters.Add(new CompletionResponseJsonConverter(secondLogger));

		JsonSerializer.Deserialize<CompletionResponse>("{}", firstOptions);
		JsonSerializer.Deserialize<CompletionResponse>("{}", secondOptions);
		JsonSerializer.Deserialize<CompletionResponse>("{}", firstOptions);

		Assert.HasCount(2, firstLogger.Logs);
		Assert.HasCount(1, secondLogger.Logs);
	}

	[TestMethod]
	public void Deserialize_SkipsNonObjectItemsInArrayPayload()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>("""["unexpected", 5, null, { "label": "call" }]""");

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);
		Assert.AreEqual("call", response.Items[0].Label);
	}

	[TestMethod]
	public void Deserialize_SkipsNonObjectItemsInCompletionListPayload()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": { "insertTextFormat": 2 },
			  "items": [ 7, { "label": "call" } ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);
		Assert.AreEqual(InsertTextFormat.Snippet, response.Items[0].InsertTextFormat);
	}

	[TestMethod]
	public void Deserialize_SkipsItemWithIllegalTextEditUnionAndKeepsValidItems()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		var options = new JsonSerializerOptions();
		options.Converters.Add(new CompletionResponseJsonConverter(logger));

		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "items": [
			    {
			      "label": "broken",
			      "textEdit": {
			        "newText": "broken",
			        "range": {
			          "start": { "line": 0, "character": 0 },
			          "end": { "line": 0, "character": 1 }
			        },
			        "insert": {
			          "start": { "line": 0, "character": 0 },
			          "end": { "line": 0, "character": 0 }
			        }
			      }
			    },
			    { "label": "call", "kind": 3 }
			]
			}
			""",

			options
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);
		Assert.AreEqual("call", response.Items[0].Label);
		Assert.AreEqual(CompletionItemKind.Function, response.Items[0].Kind);
		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void Deserialize_PreservesCompletionListMetadata()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": true,
			  "items": [
			    {
			      "label": "spawn",
			      "kind": 3,
			      "insertText": "spawn",
			      "filterText": "spawn"
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsTrue(response.IsIncomplete);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);
		Assert.AreEqual("spawn", response.Items[0].Label);
	}

	[TestMethod]
	public void Deserialize_ParsesArrayPayload()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			[
			  {
			    "label": "spawn",
			    "kind": 3,
			    "insertText": "spawn",
			    "filterText": "spawn"
			  }
			]
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsFalse(response.IsIncomplete);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);
		Assert.AreEqual("spawn", response.Items[0].Label);
	}

	[TestMethod]
	public void Deserialize_IgnoresNonBooleanIncompleteFlag()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": "yes",
			  "items": [
			    {
			      "label": "spawn",
			      "kind": 3,
			      "insertText": "spawn",
			      "filterText": "spawn"
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsFalse(response.IsIncomplete);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);
	}

	[TestMethod]
	public void Deserialize_IgnoresMalformedCompletionListItemsShape()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		var options = new JsonSerializerOptions();
		options.Converters.Add(new CompletionResponseJsonConverter(logger));

		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": true,
			  "items": {
			    "label": "spawn"
			  }
			}
			""",

			options
		);

		Assert.IsNotNull(response);
		Assert.IsNull(response.Items);
		Assert.IsFalse(response.IsIncomplete);

		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void Deserialize_LogsWhenCompletionListItemsPropertyIsMissing()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		var options = new JsonSerializerOptions();
		options.Converters.Add(new CompletionResponseJsonConverter(logger));

		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": true
			}
			""",

			options
		);

		Assert.IsNotNull(response);
		Assert.IsNull(response.Items);
		Assert.IsFalse(response.IsIncomplete);

		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void SerializeCompletionResponse_WritesRoundTrippableCompletionListShape()
	{
		var response = new CompletionResponse(
			[
				new CompletionItemPayload
				{
					Label = "spawn",
					Kind = CompletionItemKind.Function,
					InsertText = "spawn",
				},
			],

			isIncomplete: true
		);

		string json = JsonSerializer.Serialize(response);
		CompletionResponse? roundTripped = JsonSerializer.Deserialize<CompletionResponse>(json);

		Assert.AreEqual("{\"isIncomplete\":true,\"items\":[{\"label\":\"spawn\",\"kind\":3,\"insertText\":\"spawn\"}]}", json);
		Assert.IsNotNull(roundTripped);
		Assert.IsTrue(roundTripped.IsIncomplete);
		Assert.IsNotNull(roundTripped.Items);
		Assert.HasCount(1, roundTripped.Items);
		Assert.AreEqual("spawn", roundTripped.Items[0].Label);
	}

	[TestMethod]
	public void Deserialize_ParsesCompletionProtocolDepthFieldsAsTypedMembers()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": false,
			  "items": [
			    {
			      "label": "print",
			      "tags": [1],
			      "commitCharacters": ["(", ","],
			      "additionalTextEdits": [
			        {
			          "range": {
			            "start": { "line": 0, "character": 0 },
			            "end": { "line": 0, "character": 0 }
			          },
			          "newText": "local print = print\n"
			        }
			      ]
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);

		CompletionItemPayload item = response.Items[0];

		Assert.IsNotNull(item.Tags);
		Assert.HasCount(1, item.Tags);
		Assert.AreEqual(CompletionItemTag.Deprecated, item.Tags[0]);

		Assert.IsNotNull(item.CommitCharacters);
		Assert.AreSequenceEqual(["(", ","], [.. item.CommitCharacters]);

		Assert.IsNotNull(item.AdditionalTextEdits);
		Assert.HasCount(1, item.AdditionalTextEdits);

		TextEditPayload additionalEdit = item.AdditionalTextEdits[0];

		Assert.IsTrue(additionalEdit.Range.HasValue);
		Assert.AreEqual(0, additionalEdit.Range.GetValueOrDefault().Start.Character);
		Assert.AreEqual("local print = print\n", additionalEdit.NewText);

		// The fields are modeled, so they must not fall back to extension data.
		if (item.ExtensionData is not null)
		{
			Assert.IsFalse(item.ExtensionData.ContainsKey("tags"));
			Assert.IsFalse(item.ExtensionData.ContainsKey("commitCharacters"));
			Assert.IsFalse(item.ExtensionData.ContainsKey("additionalTextEdits"));
		}
	}

	[TestMethod]
	public void Deserialize_AppliesCommitCharacterDefaultsOnlyWhenItemLacksThem()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "isIncomplete": false,
			  "itemDefaults": {
			    "commitCharacters": [".", ":"]
			  },
			  "items": [
			    { "label": "first" },
			    { "label": "second", "commitCharacters": ["("] }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);

		CompletionItemPayload first = response.Items[0];
		CompletionItemPayload second = response.Items[1];

		Assert.IsNotNull(first.CommitCharacters);
		Assert.AreSequenceEqual([".", ":"], [.. first.CommitCharacters]);
		Assert.IsNotNull(second.CommitCharacters);
		Assert.AreSequenceEqual(["("], [.. second.CommitCharacters]);
	}

	[TestMethod]
	public void Deserialize_CasingVariantItemMemberWinsOverTheDefault()
	{
		// The protocol serializer binds members case-insensitively, so the default merge must detect a casing variant;
		// otherwise it appends the canonical default after the item member and the default wins.
		var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": {
			    "commitCharacters": [".", ":"]
			  },
			  "items": [
			    { "Label": "variant", "CommitCharacters": ["("] }
			  ]
			}
			""",

			options
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);

		CompletionItemPayload item = response.Items[0];

		Assert.AreEqual("variant", item.Label);
		Assert.IsNotNull(item.CommitCharacters);
		Assert.AreSequenceEqual(["("], [.. item.CommitCharacters]);
	}

	[TestMethod]
	public void Deserialize_CasingVariantLabelSynthesizesTheDefaultTextEdit()
	{
		var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": {
			    "editRange": {
			      "start": { "line": 0, "character": 0 },
			      "end": { "line": 0, "character": 6 }
			    }
			  },
			  "items": [
			    { "Label": "casing" }
			  ]
			}
			""",

			options
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);

		CompletionItemPayload item = response.Items[0];

		Assert.AreEqual("casing", item.Label);
		Assert.IsInstanceOfType<CompletionRangeTextEditPayload>(item.TextEdit);
		Assert.AreEqual("casing", item.TextEdit!.NewText);
	}

	[TestMethod]
	public void SerializeCompletionItemPayload_RoundTripsCompletionProtocolDepthFields()
	{
		CompletionItemPayload? payload = JsonSerializer.Deserialize<CompletionItemPayload>(
			"""
			{
			  "label": "print",
			  "tags": [1],
			  "commitCharacters": ["("],
			  "additionalTextEdits": [
			    {
			      "range": {
			        "start": { "line": 0, "character": 0 },
			        "end": { "line": 0, "character": 0 }
			      },
			      "newText": "local print = print"
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(payload);

		string json = JsonSerializer.Serialize(payload);

		Assert.IsTrue(json.Contains("\"tags\":[1]", StringComparison.Ordinal), json);
		Assert.IsTrue(json.Contains("\"commitCharacters\":[\"(\"]", StringComparison.Ordinal), json);
		Assert.IsTrue(json.Contains("\"additionalTextEdits\":", StringComparison.Ordinal), json);
		Assert.IsTrue(json.Contains("\"newText\":\"local print = print\"", StringComparison.Ordinal), json);
	}

	[TestMethod]
	public void Deserialize_ItemDefaults_AreReadOnceForTheWholeList()
	{
		const int itemCount = 50;

		string items = string.Join(",", Enumerable.Range(0, itemCount).Select(index => $$"""{ "label": "item{{index}}" }"""));

		var rangeReads = new RecordingRangeConverter();
		var options = new JsonSerializerOptions { Converters = { rangeReads } };

		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			$$"""
			{
			  "itemDefaults": {
			    "editRange": {
			      "start": { "line": 3, "character": 1 },
			      "end": { "line": 3, "character": 6 }
			    },
			    "commitCharacters": [".", ":"],
			    "insertTextFormat": 2,
			    "data": { "origin": "defaults" }
			  },
			  "items": [ {{items}} ]
			}
			""",

			options
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(itemCount, response.Items);

		for (int index = 0; index < itemCount; index++)
		{
			CompletionItemPayload item = response.Items[index];

			Assert.AreEqual("item" + index, item.Label);
			Assert.AreSequenceEqual([".", ":"], [.. item.CommitCharacters!]);
			Assert.AreEqual(InsertTextFormat.Snippet, item.InsertTextFormat);

			var edit = (CompletionRangeTextEditPayload)item.TextEdit!;

			Assert.AreEqual("item" + index, edit.NewText);
			Assert.AreEqual(new RangePayload(new PositionPayload(3, 1), new PositionPayload(3, 6)), edit.Range);
			Assert.AreEqual("defaults", item.ExtensionData!["data"].GetProperty("origin").GetString());
		}

		// The list-level values are shared, not parsed again for each item.
		Assert.AreSame(response.Items[0].CommitCharacters, response.Items[itemCount - 1].CommitCharacters);
		Assert.AreEqual(1, rangeReads.ReadCount);
	}

	[TestMethod]
	public void Deserialize_InsertTextModeDefault_FillsTheItemsThatCarryNone()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": { "insertTextMode": 1 },
			  "items": [
			    { "label": "inherits" },
			    { "label": "null-mode", "insertTextMode": null },
			    { "label": "own-mode", "insertTextMode": 2 }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(3, response.Items);
		Assert.AreEqual(InsertTextMode.AsIs, response.Items[0].InsertTextMode);
		Assert.AreEqual(InsertTextMode.AsIs, response.Items[1].InsertTextMode);
		Assert.AreEqual(InsertTextMode.AdjustIndentation, response.Items[2].InsertTextMode);
	}

	[TestMethod]
	public void Deserialize_ListWithoutAnInsertTextModeDefault_LeavesTheModeOfAnItemUnset()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": { "insertTextFormat": 2 },
			  "items": [ { "label": "plain" } ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.IsNull(response.Items[0].InsertTextMode);
	}

	[TestMethod]
	public void Deserialize_ItemMembers_WinOverTheListDefaultsOneMemberAtATime()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": {
			    "editRange": {
			      "start": { "line": 0, "character": 0 },
			      "end": { "line": 0, "character": 2 }
			    },
			    "commitCharacters": ["."],
			    "insertTextFormat": 2,
			    "data": "default-data"
			  },
			  "items": [
			    { "label": "own-format", "insertTextFormat": 1 },
			    { "label": "null-members", "commitCharacters": null, "insertTextFormat": null, "data": null },
			    {
			      "label": "own-edit",
			      "textEdit": {
			        "newText": "own",
			        "range": {
			          "start": { "line": 5, "character": 0 },
			          "end": { "line": 5, "character": 1 }
			        }
			      }
			    },
			    { "label": "own-data", "data": "item-data", "textEditText": "synthesized" }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(4, response.Items);

		CompletionItemPayload ownFormat = response.Items[0];

		Assert.AreEqual(InsertTextFormat.PlainText, ownFormat.InsertTextFormat);
		Assert.AreSequenceEqual(["."], [.. ownFormat.CommitCharacters!]);
		Assert.AreEqual("own-format", ownFormat.TextEdit!.NewText);
		Assert.AreEqual("default-data", ownFormat.ExtensionData!["data"].GetString());

		CompletionItemPayload nullMembers = response.Items[1];

		Assert.AreEqual(InsertTextFormat.Snippet, nullMembers.InsertTextFormat);
		Assert.AreSequenceEqual(["."], [.. nullMembers.CommitCharacters!]);
		Assert.AreEqual("default-data", nullMembers.ExtensionData!["data"].GetString());

		CompletionItemPayload ownEdit = response.Items[2];

		Assert.AreEqual("own", ownEdit.TextEdit!.NewText);
		Assert.AreEqual(5, ((CompletionRangeTextEditPayload)ownEdit.TextEdit).Range.Start.Line);
		Assert.AreEqual(InsertTextFormat.Snippet, ownEdit.InsertTextFormat);

		CompletionItemPayload ownData = response.Items[3];

		Assert.AreEqual("synthesized", ownData.TextEdit!.NewText);
		Assert.AreEqual("item-data", ownData.ExtensionData!["data"].GetString());
	}

	[TestMethod]
	public void Deserialize_ItemsThatCarryTheirOwnMembers_NeverReadAMalformedDefault()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": {
			    "editRange": { "start": { "line": 0 }, "end": { "line": 0, "character": 2 } },
			    "commitCharacters": { "not": "a list" },
			    "insertTextFormat": "snippet"
			  },
			  "items": [
			    {
			      "label": "complete",
			      "commitCharacters": ["("],
			      "insertTextFormat": 1,
			      "textEdit": {
			        "newText": "complete",
			        "range": { "start": { "line": 1, "character": 0 }, "end": { "line": 1, "character": 1 } }
			      }
			    }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(1, response.Items);
		Assert.AreSequenceEqual(["("], [.. response.Items[0].CommitCharacters!]);
		Assert.AreEqual(InsertTextFormat.PlainText, response.Items[0].InsertTextFormat);
		Assert.AreEqual(1, ((CompletionRangeTextEditPayload)response.Items[0].TextEdit!).Range.Start.Line);
	}

	[TestMethod]
	[DataRow("""{ "not": "a list" }""", "commitCharacters")]
	[DataRow("\"snippet\"", "insertTextFormat")]
	[DataRow("""{ "start": { "line": 0 }, "end": { "line": 0, "character": 2 } }""", "editRange")]
	public void Deserialize_ItemThatNeedsAMalformedDefault_FailsTheList(string malformedDefault, string member)
	{
		string json = $$"""
			{
			  "itemDefaults": { "{{member}}": {{malformedDefault}} },
			  "items": [ { "label": "needs-the-default" } ]
			}
			""";

		Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<CompletionResponse>(json));
	}

	[TestMethod]
	public void Deserialize_DefaultEditRangeOfUnknownShape_LeavesTheTextEditEmpty()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": { "editRange": { "unexpected": true } },
			  "items": [ { "label": "first" }, { "label": "second" } ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(2, response.Items);
		Assert.IsNull(response.Items[0].TextEdit);
		Assert.IsNull(response.Items[1].TextEdit);
	}

	/// <summary>
	/// Counts the ranges that the serializer reads and binds them by hand, so a test sees how often a list default
	/// is read.
	/// </summary>
	private sealed class RecordingRangeConverter : JsonConverter<RangePayload>
	{
		public int ReadCount { get; private set; }

		public override RangePayload Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			ReadCount++;

			using var document = JsonDocument.ParseValue(ref reader);

			return new RangePayload(ReadPosition(document.RootElement.GetProperty("start")), ReadPosition(document.RootElement.GetProperty("end")));
		}

		public override void Write(Utf8JsonWriter writer, RangePayload value, JsonSerializerOptions options) => throw new NotSupportedException();

		private static PositionPayload ReadPosition(JsonElement element) =>
			new(element.GetProperty("line").GetInt32(), element.GetProperty("character").GetInt32());
	}
}

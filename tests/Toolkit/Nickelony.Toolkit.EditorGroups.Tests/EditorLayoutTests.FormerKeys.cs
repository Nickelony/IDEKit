using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nickelony.Toolkit.EditorGroups.Tests;

public sealed partial class EditorLayoutTests
{
	private static readonly JsonSerializerOptions s_camelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	private static readonly (string Current, string Former)[] s_formerKeys =
	[
		("Shares", "Sizes"),
		("DocumentUri", "Document"),
		("ActiveDocumentUri", "ActiveDocument"),
		("RecentDocumentUris", "RecentDocuments"),
	];

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void Restore_AStateSavedUnderTheFormerKeys_ReadsThemUnderTheNewNames(bool camelCase)
	{
		EditorLayout source = BuildBusyLayout(out _);
		JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;
		JsonNode saved = JsonSerializer.SerializeToNode(source.Capture(), options)!;

		foreach ((string current, string former) in s_formerKeys)
			Assert.IsGreaterThan(0, RenameKeys(saved, Name(current, camelCase), Name(former, camelCase)), $"The state holds no '{current}'.");

		string json = saved.ToJsonString();

		foreach ((string current, string former) in s_formerKeys)
		{
			Assert.Contains($"\"{Name(former, camelCase)}\":", json);
			Assert.DoesNotContain($"\"{Name(current, camelCase)}\":", json);
		}

		EditorLayoutState read = JsonSerializer.Deserialize<EditorLayoutState>(json, options)!;
		var target = new EditorLayout();

		target.Restore(read, (_, _) => EditorTabRestoreDecision.Keep());

		Assert.AreEqual(Shape(source), Shape(target));
		Assert.AreEqual(source.ActiveGroup.Id, target.ActiveGroup.Id);

		for (int i = 0; i < source.Groups.Count; i++)
		{
			Assert.AreSequenceEqual(source.Groups[i].RecentTabs.Select(tab => tab.DocumentUri), target.Groups[i].RecentTabs.Select(tab => tab.DocumentUri));
			Assert.AreEqual(source.Groups[i].ActiveTab?.DocumentUri, target.Groups[i].ActiveTab?.DocumentUri);
		}
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void Arrange_AStateSavedUnderTheFormerKeys_ReadsThemUnderTheNewNames(bool camelCase)
	{
		EditorLayout source = BuildBusyLayout(out _);
		JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;
		JsonNode saved = JsonSerializer.SerializeToNode(source.Capture(), options)!;

		foreach ((string current, string former) in s_formerKeys)
			Assert.IsGreaterThan(0, RenameKeys(saved, Name(current, camelCase), Name(former, camelCase)), $"The state holds no '{current}'.");

		EditorLayoutState read = JsonSerializer.Deserialize<EditorLayoutState>(saved.ToJsonString(), options)!;
		EditorLayout target = OpenInOneGroup(["a", "b", "p", "right", "below", "float"], out _);

		target.Arrange(read);

		Assert.AreEqual(PlainShape(source), Shape(target));
		Assert.AreEqual(source.ActiveGroup.Id, target.ActiveGroup.Id);

		for (int i = 0; i < source.Groups.Count; i++)
		{
			Assert.AreEqual(source.Groups[i].ActiveTab?.DocumentUri, target.Groups[i].ActiveTab?.DocumentUri);

			Assert.AreSequenceEqual(
				source.Groups[i].RecentTabs.Select(tab => tab.DocumentUri),
				target.Groups[i].RecentTabs.Select(tab => tab.DocumentUri)
			);
		}
	}

	[TestMethod]
	public void Restore_AStateThatHoldsBothTheFormerAndTheNewKeys_TakesTheFormerOnes()
	{
		var source = new EditorLayout();

		EditorTab a = source.Open(Uri("a"), tag: "a");

		_ = source.Open(Uri("b"), tag: "b");
		_ = source.Open(Uri("c"), tag: "c");
		_ = source.Split(tab: a, direction: EditorSplitDirection.Right, tag: "d", documentUri: Uri("d"));

		source.SetShares(Assert.IsInstanceOfType<EditorSplit>(source.MainArea.Root), [3, 1]);

		JsonNode saved = JsonSerializer.SerializeToNode(source.Capture())!;

		var formerDocuments = new Dictionary<string, string>
		{
			[Uri("a").ToString()] = Uri("former-a").ToString(),
			[Uri("b").ToString()] = Uri("former-b").ToString(),
			[Uri("c").ToString()] = Uri("former-c").ToString(),
			[Uri("d").ToString()] = Uri("former-d").ToString(),
		};

		// The JSON of a file that holds both keys: the former key beside the new one, with another value.
		AddFormerKeys(saved, formerDocuments);

		// In the group of three tabs, the former keys name another tab as the active one and another order of use than the new keys do.
		JsonObject threeTabs = saved["Groups"]!.AsArray().Select(group => group!.AsObject()).Single(group => group["Tabs"]!.AsArray().Count == 3);

		threeTabs["ActiveDocument"] = Uri("former-b").ToString();
		threeTabs["RecentDocuments"] = new JsonArray(
			[.. new[] { "former-c", "former-b", "former-a" }.Select(name => JsonValue.Create(Uri(name).ToString()))]
		);

		var target = new EditorLayout();

		target.Restore(JsonSerializer.Deserialize<EditorLayoutState>(saved.ToJsonString())!, (_, _) => EditorTabRestoreDecision.Keep());

		var split = Assert.IsInstanceOfType<EditorSplit>(target.MainArea.Root);

		Assert.AreSequenceEqual([0.25, 0.75], split.Shares.Select(share => Math.Round(share, 4)));

		foreach (string name in new[] { "a", "b", "c", "d" })
		{
			Assert.IsNotNull(target.FindTab(Uri("former-" + name)));
			Assert.IsNull(target.FindTab(Uri(name)));
		}

		EditorGroup group3 = target.Groups.Single(group => group.Tabs.Count == 3);

		// The new keys name the documents a, b and c, which the restored tabs do not show, so only the former keys can give this order.
		Assert.AreEqual(Uri("former-b"), group3.ActiveTab!.DocumentUri);
		Assert.AreSequenceEqual(
			[Uri("former-b"), Uri("former-c"), Uri("former-a")],
			group3.RecentTabs.Select(tab => tab.DocumentUri)
		);

		EditorGroup single = target.Groups.Single(group => group.Tabs.Count == 1);

		Assert.AreEqual(Uri("former-d"), single.ActiveTab!.DocumentUri);
		Assert.AreEqual(Uri("former-d"), Assert.ContainsSingle(single.RecentTabs).DocumentUri);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void Capture_NeverWritesTheFormerKeys_EvenAfterARestoreOfAFileThatHeldThem(bool camelCase)
	{
		JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;
		JsonNode formerFile = JsonSerializer.SerializeToNode(BuildBusyLayout(out _).Capture(), options)!;

		foreach ((string current, string former) in s_formerKeys)
			_ = RenameKeys(formerFile, Name(current, camelCase), Name(former, camelCase));

		var restored = new EditorLayout();

		restored.Restore(JsonSerializer.Deserialize<EditorLayoutState>(formerFile.ToJsonString(), options)!, (_, _) => EditorTabRestoreDecision.Keep());

		foreach (EditorLayout layout in new[] { BuildBusyLayout(out _), restored })
		{
			string saved = JsonSerializer.Serialize(layout.Capture(), options);

			foreach ((string current, string former) in s_formerKeys)
			{
				Assert.Contains($"\"{Name(current, camelCase)}\":", saved);
				Assert.DoesNotContain($"\"{Name(former, camelCase)}\":", saved);
			}
		}
	}

	// Adds the former key beside each new key, with a value that differs from it.
	private static void AddFormerKeys(JsonNode? node, Dictionary<string, string> formerDocuments)
	{
		switch (node)
		{
			case JsonObject obj:
				foreach (KeyValuePair<string, JsonNode?> property in obj.ToArray())
				{
					AddFormerKeys(property.Value, formerDocuments);

					switch (property.Key)
					{
						case "Shares" when property.Value is JsonArray shares:
							obj["Sizes"] = new JsonArray([.. shares.Reverse().Select(share => JsonValue.Create(share!.GetValue<double>()))]);
							break;

						case "DocumentUri":
							obj["Document"] = formerDocuments[property.Value!.GetValue<string>()];
							break;

						case "ActiveDocumentUri" when property.Value is not null:
							obj["ActiveDocument"] = formerDocuments[property.Value.GetValue<string>()];
							break;

						case "RecentDocumentUris" when property.Value is JsonArray recent:
							obj["RecentDocuments"] = new JsonArray([.. recent.Select(text => JsonValue.Create(formerDocuments[text!.GetValue<string>()]))]);
							break;
					}
				}

				break;

			case JsonArray array:
				foreach (JsonNode? item in array)
					AddFormerKeys(item, formerDocuments);

				break;
		}
	}

	private static string Name(string key, bool camelCase) => camelCase ? JsonNamingPolicy.CamelCase.ConvertName(key) : key;

	// Renames every property called from to to, at any depth, and returns how many it renamed.
	private static int RenameKeys(JsonNode? node, string from, string to)
	{
		int renamed = 0;

		switch (node)
		{
			case JsonObject obj:
				foreach (KeyValuePair<string, JsonNode?> property in obj.ToArray())
				{
					renamed += RenameKeys(property.Value, from, to);

					if (property.Key != from)
						continue;

					_ = obj.Remove(from);
					obj[to] = property.Value;
					renamed++;
				}

				break;

			case JsonArray array:
				foreach (JsonNode? item in array)
					renamed += RenameKeys(item, from, to);

				break;
		}

		return renamed;
	}
}

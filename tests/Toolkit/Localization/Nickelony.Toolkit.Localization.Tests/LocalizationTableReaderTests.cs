namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Covers the flattening of a file and the reserved <c>$</c> markers that name an ordinal or a select object.
/// </summary>
[TestClass]
public sealed class LocalizationTableReaderTests
{
	private const string Markers = """
		{
			"Rooms": { "one": "{count} room", "other": "{count} rooms" },
			"Place": { "$plural": "ordinal", "one": "{count}st", "two": "{count}nd", "few": "{count}rd", "other": "{count}th" },
			"Owner": {
				"$select": "gender",
				"female": "Her rooms",
				"male": { "one": "His room", "other": "His rooms" },
				"other": "Their rooms"
			},
			"Plain": "Text"
		}
		""";

	private static Localizer Load(string json, out List<LocalizationIssue> issues)
	{
		var localizer = new Localizer(new FakeLocalizationFileSource().With("en", "App", json));

		issues = [];

		List<LocalizationIssue> collected = issues;

		localizer.IssueReported += (_, e) => collected.Add(e.Issue);

		Assert.IsTrue(localizer.LoadLanguage("en"));

		return localizer;
	}

	[TestMethod]
	public void Read_AFileWithNoMarker_FlattensNestedObjectsAndPluralFormsAsBefore()
	{
		Dictionary<string, string> table = LocalizationTableReader.Read(
			"""{ "A": { "B": "text", "Rooms": { "one": "x", "other": "y" } }, "Count": 3, "List": [ "z" ] }"""
		);

		Assert.HasCount(3, table);
		Assert.AreEqual("text", table["A.B"]);
		Assert.AreEqual("x", table["A.Rooms.one"]);
		Assert.AreEqual("y", table["A.Rooms.other"]);
	}

	[TestMethod]
	public void Read_AnExplicitCardinalMarker_IsTheSameAsNoMarkerAndIsNeverAKey()
	{
		var reports = new List<string>();

		Dictionary<string, string> table = LocalizationTableReader.Read(
			"""{ "Rooms": { "$plural": "cardinal", "one": "x", "other": "y" } }""",
			(key, message) => reports.Add(key + ": " + message)
		);

		CollectionAssert.AreEquivalent(new[] { "Rooms.one", "Rooms.other" }, table.Keys.ToArray());
		Assert.IsEmpty(reports);
	}

	[TestMethod]
	public void Read_ACommentMarkerAndASchemaMarkerAtTheRoot_AreIgnoredWithoutAReport()
	{
		var reports = new List<string>();

		Dictionary<string, string> table = LocalizationTableReader.Read(
			"""{ "$schema": "./schema.json", "$comment": "root note", "Rooms": { "$comment": "note", "one": "x", "other": "y" } }""",
			(key, message) => reports.Add(key + ": " + message)
		);

		CollectionAssert.AreEquivalent(new[] { "Rooms.one", "Rooms.other" }, table.Keys.ToArray());
		Assert.IsEmpty(reports);
	}

	[TestMethod]
	public void Read_AnOrdinalObject_IsSkippedWholeAndReportedWithItsKey()
	{
		var reports = new List<(string Key, string Message)>();

		Dictionary<string, string> table = LocalizationTableReader.Read(Markers, (key, message) => reports.Add((key, message)));

		Assert.IsFalse(table.Keys.Any(key => key.StartsWith("Place", StringComparison.Ordinal)));
		Assert.IsTrue(reports.Any(report => report.Key == "Place" && report.Message.Contains("ordinal", StringComparison.Ordinal)));
	}

	[TestMethod]
	public void Read_ASelectObject_IsSkippedWholeWithItsNestedPluralAndReportedWithItsKey()
	{
		var reports = new List<(string Key, string Message)>();

		Dictionary<string, string> table = LocalizationTableReader.Read(Markers, (key, message) => reports.Add((key, message)));

		Assert.IsFalse(table.Keys.Any(key => key.StartsWith("Owner", StringComparison.Ordinal)));
		Assert.IsTrue(reports.Any(report => report.Key == "Owner" && report.Message.Contains("select", StringComparison.Ordinal)));
	}

	[TestMethod]
	public void Read_AMarkedObject_LeavesItsSiblingsReadable()
	{
		Dictionary<string, string> table = LocalizationTableReader.Read(Markers);

		CollectionAssert.AreEquivalent(new[] { "Rooms.one", "Rooms.other", "Plain" }, table.Keys.ToArray());
	}

	[TestMethod]
	[DataRow("""{ "Place": { "$plural": "Ordinal", "one": "x", "other": "y" } }""")]
	[DataRow("""{ "Place": { "$plural": 2, "one": "x", "other": "y" } }""")]
	[DataRow("""{ "Place": { "$plural": null, "one": "x", "other": "y" } }""")]
	[DataRow("""{ "Place": { "$select": 5, "one": "x", "other": "y" } }""")]
	public void Read_AKindMarkerWithAValueItDoesNotKnow_SkipsTheObject(string json)
	{
		var reports = new List<string>();

		Dictionary<string, string> table = LocalizationTableReader.Read(json, (_, message) => reports.Add(message));

		Assert.IsEmpty(table);
		Assert.HasCount(1, reports);
	}

	[TestMethod]
	public void Read_AnUnknownMarker_IsIgnoredAndItsSiblingsStayReadable()
	{
		var reports = new List<(string Key, string Message)>();

		Dictionary<string, string> table = LocalizationTableReader.Read(
			"""{ "Rooms": { "$gender": "x", "one": "a", "other": "b" }, "$version": 2, "Plain": "c" }""",
			(key, message) => reports.Add((key, message))
		);

		CollectionAssert.AreEquivalent(new[] { "Rooms.one", "Rooms.other", "Plain" }, table.Keys.ToArray());
		Assert.HasCount(2, reports);
		Assert.IsTrue(reports.Any(report => report.Key == "Rooms" && report.Message.Contains("$gender", StringComparison.Ordinal)));
		Assert.IsTrue(reports.Any(report => report.Key.Length == 0 && report.Message.Contains("$version", StringComparison.Ordinal)));
	}

	[TestMethod]
	public void Read_ASchemaMarkerBelowTheRoot_IsReported()
	{
		var reports = new List<string>();

		LocalizationTableReader.Read("""{ "Rooms": { "$schema": "x", "other": "y" } }""", (_, message) => reports.Add(message));

		Assert.HasCount(1, reports);
	}

	[TestMethod]
	public void LoadLanguage_AFileWithMarkers_ReportsEachMarkedObjectOnceAsAnUnsupportedMarker()
	{
		Localizer localizer = Load(Markers, out List<LocalizationIssue> issues);

		_ = localizer["App.Plain"];
		_ = localizer.GetPlural("App.Rooms", 2);
		_ = localizer.GetPlural("App.Rooms", 3);

		Assert.AreEqual(2, issues.Count(issue => issue.Kind == LocalizationIssueKind.UnsupportedMarker));

		LocalizationIssue ordinal = issues.Single(issue => issue.Key == "App.Place");

		Assert.AreEqual(LocalizationIssueKind.UnsupportedMarker, ordinal.Kind);
		Assert.AreEqual("en", ordinal.LanguageTag);
		Assert.AreEqual("App", ordinal.FileName);
		Assert.IsTrue(issues.Any(issue => issue.Key == "App.Owner"));
	}

	[TestMethod]
	public void GetPlural_ACardinalCallOnAnOrdinalObject_ShowsTheLastSegmentAndNeverAWrongForm()
	{
		Localizer localizer = Load(Markers, out List<LocalizationIssue> issues);

		Assert.AreEqual("Place", localizer.GetPlural("App.Place", 1));
		Assert.AreEqual("Place", localizer.GetPlural("App.Place", 3));
		Assert.IsTrue(issues.Any(issue => issue.Kind == LocalizationIssueKind.MissingKey && issue.Key == "App.Place"));
	}

	[TestMethod]
	public void GetLoadedKeys_AMarkedObject_ContributesNoKey()
	{
		Localizer localizer = Load(Markers, out _);

		_ = localizer["App.Plain"];

		CollectionAssert.AreEquivalent(new[] { "App.Rooms", "App.Plain" }, localizer.GetLoadedKeys().ToArray());
	}

	[TestMethod]
	public void Read_AMemberNamedWithADollar_IsReservedAndNeverAKey()
	{
		Dictionary<string, string> table = LocalizationTableReader.Read("""{ "$Title": "x", "Title": "y" }""");

		Assert.HasCount(1, table);
		Assert.AreEqual("y", table["Title"]);
	}
}

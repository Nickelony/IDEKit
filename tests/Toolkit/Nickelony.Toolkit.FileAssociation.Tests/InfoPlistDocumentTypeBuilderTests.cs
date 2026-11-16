using System.Xml.Linq;

namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>Covers the plist entries that stand in for a run-time association on macOS.</summary>
[TestClass]
public sealed class InfoPlistDocumentTypeBuilderTests
{
	private static XElement Parse(string fragment) => XElement.Parse($"<dict>{fragment}</dict>");

	[TestMethod]
	public void Build_OneRequest_DeclaresTheDocumentTypeAndTheExportedType()
	{
		XElement dict = Parse(InfoPlistDocumentTypeBuilder.Build("com.example.editor", [FileAssociationTestHelpers.Request(".PRJ2")]));

		string[] keys = [.. dict.Elements("key").Select(key => key.Value)];
		Assert.AreSequenceEqual(["CFBundleDocumentTypes", "UTExportedTypeDeclarations"], keys);

		XElement document = dict.Elements("array").First().Element("dict")!;

		Assert.Contains("com.example.editor.prj2", [.. document.Descendants("string").Select(value => value.Value)]);
		Assert.Contains("TombEditor Project File", [.. document.Descendants("string").Select(value => value.Value)]);
		Assert.Contains("te_file.ico", [.. document.Descendants("string").Select(value => value.Value)]);

		XElement exported = dict.Elements("array").Last().Element("dict")!;

		Assert.Contains("PRJ2", [.. exported.Descendants("string").Select(value => value.Value)]);
		Assert.Contains("public.data", [.. exported.Descendants("string").Select(value => value.Value)]);
	}

	[TestMethod]
	public void Build_TwoRequests_DeclaresOneTypePerRequest()
	{
		XElement dict = Parse(
			InfoPlistDocumentTypeBuilder.Build(
				"com.example.editor",
				[FileAssociationTestHelpers.Request(".prj2"), FileAssociationTestHelpers.Request(".wad2", withIcon: false)]
			)
		);

		Assert.HasCount(2, dict.Elements("array").First().Elements("dict"));
		Assert.HasCount(2, dict.Elements("array").Last().Elements("dict"));
	}

	[TestMethod]
	public void Build_ADescriptionWithMarkup_EscapesIt()
	{
		string fragment = InfoPlistDocumentTypeBuilder.Build(
			"com.example.editor",
			[FileAssociationTestHelpers.Request(description: "Rock & <Roll>")]
		);

		Assert.Contains("Rock &amp; &lt;Roll&gt;", fragment);

		Assert.AreEqual(
			"Rock & <Roll>",
			Parse(fragment).Descendants("string").First(value => value.Value.StartsWith("Rock", StringComparison.Ordinal)).Value
		);
	}

	[TestMethod]
	public void Build_NoRequest_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => InfoPlistDocumentTypeBuilder.Build("com.example.editor", []));

	[TestMethod]
	[DataRow("")]
	[DataRow("com.example editor")]
	[DataRow("com.example.<x>")]
	public void Build_AnInvalidPrefix_Throws(string prefix) =>
		Assert.ThrowsExactly<ArgumentException>(() => InfoPlistDocumentTypeBuilder.Build(prefix, [FileAssociationTestHelpers.Request()]));
}

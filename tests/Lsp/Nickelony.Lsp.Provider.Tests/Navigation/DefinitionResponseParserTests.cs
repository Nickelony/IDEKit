using Nickelony.CodeKit.LanguageFeatures.Navigation;
using static Nickelony.Lsp.Provider.Tests.PayloadTestHelpers;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DefinitionResponseParserTests
{
	[TestMethod]
	public void Parse_UsesFirstEntryFromMultiLocationResponse()
	{
		string firstPath = TestPaths.Script("first.lua");
		string secondPath = TestPaths.Script("second.lua");

		DefinitionLocation? location = DefinitionResponseParser.Parse(
			DeserializeDefinitionResponse(
				new object[]
				{
					new
					{
						uri = new Uri(firstPath).AbsoluteUri,
						range = new { start = new { line = 2, character = 4 }, end = new { line = 2, character = 10 } },
					},

					new
					{
						uri = new Uri(secondPath).AbsoluteUri,
						range = new { start = new { line = 8, character = 1 }, end = new { line = 8, character = 5 } },
					},
				}
			)
		);

		Assert.IsNotNull(location);
		Assert.AreEqual(TestDocumentUris.Of(firstPath).ToString(), location.DocumentUri!.ToString());
		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 4), new TextPosition(2, 10)), location.TargetRange);
		Assert.IsNull(location.SelectionRange);
	}

	[TestMethod]
	public void Parse_UsesTargetSelectionRangeFromLocationLink()
	{
		string targetPath = TestPaths.Script("linked.lua");

		DefinitionLocation? location = DefinitionResponseParser.Parse(
			DeserializeDefinitionResponse(
				new
				{
					targetUri = new Uri(targetPath).AbsoluteUri,
					targetSelectionRange = new { start = new { line = 4, character = 2 }, end = new { line = 4, character = 9 } },
				}
			)
		);

		Assert.IsNotNull(location);
		Assert.AreEqual(TestDocumentUris.Of(targetPath).ToString(), location.DocumentUri!.ToString());

		// A location link without a distinct target range uses the selection range as the target.
		var expectedRange = new TextPositionRange(new TextPosition(4, 2), new TextPosition(4, 9));

		Assert.AreEqual(expectedRange, location.TargetRange);
		Assert.AreEqual(expectedRange, location.SelectionRange);
	}

	[TestMethod]
	public void Parse_KeepsDistinctTargetAndSelectionRanges()
	{
		string targetPath = TestPaths.Script("linked.lua");

		DefinitionLocation? location = DefinitionResponseParser.Parse(
			DeserializeDefinitionResponse(
				new
				{
					targetUri = new Uri(targetPath).AbsoluteUri,
					targetRange = new { start = new { line = 4, character = 0 }, end = new { line = 8, character = 3 } },
					targetSelectionRange = new { start = new { line = 4, character = 2 }, end = new { line = 4, character = 9 } },
				}
			)
		);

		Assert.IsNotNull(location);
		Assert.AreEqual(TestDocumentUris.Of(targetPath).ToString(), location.DocumentUri!.ToString());
		Assert.AreEqual(new TextPositionRange(new TextPosition(4, 0), new TextPosition(8, 3)), location.TargetRange);
		Assert.AreEqual(new TextPositionRange(new TextPosition(4, 2), new TextPosition(4, 9)), location.SelectionRange);
	}

	[TestMethod]
	public void Parse_KeepsATargetInADocumentThatIsNoFile()
	{
		DefinitionLocation? location = DefinitionResponseParser.Parse(
			DeserializeDefinitionResponse(
				new
				{
					uri = "csharp:/metadata/projects/App/assemblies/System/symbols/String.cs",
					range = new { start = new { line = 5, character = 2 }, end = new { line = 5, character = 8 } },
				}
			)
		);

		Assert.IsNotNull(location);
		Assert.AreEqual("csharp:/metadata/projects/App/assemblies/System/symbols/String.cs", location.DocumentUri!.ToString());
		Assert.IsNull(location.DocumentUri.LocalPath);
		Assert.AreEqual(new TextPositionRange(new TextPosition(5, 2), new TextPosition(5, 8)), location.TargetRange);
	}

	[TestMethod]
	public void Parse_WithLocalOnly_SkipsATargetOnAnotherMachineForTheNextLocalTarget()
	{
		string localPath = TestPaths.Script("local.lua");

		DefinitionLocation? location = DefinitionResponseParser.Parse(
			DeserializeDefinitionResponse(
				new object[]
				{
					new
					{
						uri = "file://server/share/remote.lua",
						range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 1 } },
					},

					new
					{
						uri = new Uri(localPath).AbsoluteUri,
						range = new { start = new { line = 2, character = 0 }, end = new { line = 2, character = 1 } },
					},
				}
			),

			FileUriAuthorityPolicy.LocalOnly
		);

		Assert.IsNotNull(location);
		Assert.AreEqual(TestDocumentUris.Of(localPath).ToString(), location.DocumentUri!.ToString());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("file:///c:/a.lua:stream")]
	[DataRow("file:///c:/NUL")]
	public void Parse_OnWindows_SkipsATargetOnAStreamOrADeviceInsteadOfThrowing(string uri)
	{
		string localPath = TestPaths.Script("local.lua");

		DefinitionLocation? location = DefinitionResponseParser.Parse(
			DeserializeDefinitionResponse(
				new object[]
				{
					new { uri, range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 1 } } },

					new
					{
						uri = new Uri(localPath).AbsoluteUri,
						range = new { start = new { line = 2, character = 0 }, end = new { line = 2, character = 1 } },
					},
				}
			)
		);

		Assert.IsNotNull(location);
		Assert.AreEqual(TestDocumentUris.Of(localPath).ToString(), location.DocumentUri!.ToString());
	}

	[TestMethod]
	public void Parse_ReturnsNullForNegativeTargetPosition()
	{
		string targetPath = TestPaths.Script("linked.lua");

		DefinitionLocation? location = DefinitionResponseParser.Parse(
			DeserializeDefinitionResponse(
				new
				{
					targetUri = new Uri(targetPath).AbsoluteUri,
					targetSelectionRange = new { start = new { line = -1, character = 2 }, end = new { line = 4, character = 9 } },
				}
			)
		);

		Assert.IsNull(location);
	}
}

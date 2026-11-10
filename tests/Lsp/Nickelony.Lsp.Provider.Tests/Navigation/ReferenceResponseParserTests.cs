using Nickelony.CodeKit.LanguageFeatures.Navigation;
using static Nickelony.Lsp.Provider.Tests.PayloadTestHelpers;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ReferenceResponseParserTests
{
	[TestMethod]
	public void Parse_ParsesFileReferenceRanges()
	{
		string targetPath = TestPaths.Script("references.lua");

		IReadOnlyList<ReferenceLocation> locations = ReferenceResponseParser.Parse(
			DeserializeReferenceLocations(
				new object[]
				{
					new
					{
						uri = new Uri(targetPath).AbsoluteUri,
						range = new { start = new { line = 2, character = 4 }, end = new { line = 2, character = 9 } },
					},

					new
					{
						uri = "https://example.com/not-a-file.lua",
						range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } },
					},
				}
			)
		);

		Assert.HasCount(1, locations);
		Assert.AreEqual(TestDocumentUris.Of(targetPath).ToString(), locations[0].DocumentUri.ToString());
		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 4), new TextPosition(2, 9)), locations[0].Range);
	}

	[TestMethod]
	public void Parse_WithLocalOnly_DropsALocationOnAnotherMachine()
	{
		string localPath = TestPaths.Script("references.lua");

		IReadOnlyList<ReferenceLocation> locations = ReferenceResponseParser.Parse(
			DeserializeReferenceLocations(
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

		Assert.HasCount(1, locations);
		Assert.AreEqual(TestDocumentUris.Of(localPath).ToString(), locations[0].DocumentUri.ToString());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("file:///c:/a.lua:stream")]
	[DataRow("file:///c:/NUL")]
	public void Parse_OnWindows_DropsALocationOnAStreamOrADeviceInsteadOfThrowing(string uri)
	{
		string localPath = TestPaths.Script("references.lua");

		IReadOnlyList<ReferenceLocation> locations = ReferenceResponseParser.Parse(
			DeserializeReferenceLocations(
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

		Assert.HasCount(1, locations);
		Assert.AreEqual(TestDocumentUris.Of(localPath).ToString(), locations[0].DocumentUri.ToString());
	}

	[TestMethod]
	public void Parse_IgnoresNegativeProtocolRanges()
	{
		string targetPath = TestPaths.Script("references.lua");

		IReadOnlyList<ReferenceLocation> locations = ReferenceResponseParser.Parse(
			DeserializeReferenceLocations(
				new object[]
				{
					new
					{
						uri = new Uri(targetPath).AbsoluteUri,
						range = new { start = new { line = -1, character = 4 }, end = new { line = 2, character = 9 } },
					},
				}
			)
		);

		Assert.IsEmpty(locations);
	}
}

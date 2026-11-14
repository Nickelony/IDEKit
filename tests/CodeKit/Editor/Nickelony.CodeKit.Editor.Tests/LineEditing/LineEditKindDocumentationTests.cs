using System.Xml.Linq;
using Nickelony.CodeKit.Editor.LineEditing;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies that the documentation of <see cref="LineEditKind"/> says its set can grow, because a host that switches over a closed enum needs
/// no default branch, and a command added after 1.0 must not break a host that relied on that.
/// </summary>
[TestClass]
public sealed class LineEditKindDocumentationTests
{
	[TestMethod]
	public void Remarks_SayThatTheSetCanGrowSoAHostSwitchKeepsADefaultBranch()
	{
		string remarks = RemarksOf(typeof(LineEditKind));

		StringAssert.Contains(remarks, "can grow");
		StringAssert.Contains(remarks, "default branch");
	}

	private static string RemarksOf(Type type)
	{
		// The build writes the documentation file beside the assembly, and a package ships it, so the remarks are what a host reads.
		string documentationPath = Path.ChangeExtension(type.Assembly.Location, ".xml");
		string memberName = "T:" + type.FullName;

		XElement member = XDocument.Load(documentationPath).Descendants("member").Single(candidate => (string?)candidate.Attribute("name") == memberName);

		return string.Join(" ", member.Element("remarks")?.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? []);
	}
}

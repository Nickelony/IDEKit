using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class TextDocumentEditTests
{
	[TestMethod]
	public void Constructor_NullElement_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new TextDocumentEdit("a.lua", [null!]));

	[TestMethod]
	public void Constructor_StoresOwnedEditSnapshot()
	{
		var textEdits = new List<TextEdit> { new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "replacement") };

		var documentEdit = new TextDocumentEdit("doc.lua", textEdits);

		textEdits.Clear();

		Assert.AreEqual("doc.lua", documentEdit.DocumentId);
		Assert.HasCount(1, documentEdit.TextEdits);
		Assert.AreEqual("replacement", documentEdit.TextEdits[0].NewText);
	}

	[TestMethod]
	public void Equals_ValueEqualDistinctSnapshots_AreEqual()
	{
		var first = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]);
		var second = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]);

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_DifferentEdits_AreNotEqual()
	{
		var first = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]);
		var second = new TextDocumentEdit("doc.lua", [new TextEdit(default, "other")]);

		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void Version_StatesNoneByDefault() => Assert.IsNull(new TextDocumentEdit("doc.lua", []).Version);

	[TestMethod]
	public void Equals_SameEditsAndVersion_AreEqual()
	{
		var first = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]) { Version = 3 };
		var second = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]) { Version = 3 };

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_SameEditsOtherVersion_AreNotEqual()
	{
		var versioned = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]) { Version = 3 };
		var other = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]) { Version = 4 };
		var unversioned = new TextDocumentEdit("doc.lua", [new TextEdit(default, "replacement")]);

		Assert.AreNotEqual(versioned, other);
		Assert.AreNotEqual(versioned, unversioned);
	}
}

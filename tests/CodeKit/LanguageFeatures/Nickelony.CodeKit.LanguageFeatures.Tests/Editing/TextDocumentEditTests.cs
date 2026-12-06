using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class TextDocumentEditTests
{
	[TestMethod]
	public void Constructor_NullElement_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [null!]));

	[TestMethod]
	public void Constructor_StoresOwnedEditSnapshot()
	{
		var textEdits = new List<TextEdit> { new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1)), "replacement") };

		var documentEdit = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), textEdits);

		textEdits.Clear();

		Assert.AreEqual(TestDocumentUris.Of("doc.lua").ToString(), documentEdit.DocumentUri.ToString());
		Assert.HasCount(1, documentEdit.TextEdits);
		Assert.AreEqual("replacement", documentEdit.TextEdits[0].NewText);
	}

	[TestMethod]
	public void UnknownVersion_IsTheReservedLowestValue_AndNoEditStatesItByDefault()
	{
		Assert.AreEqual(long.MinValue, TextDocumentEdit.UnknownVersion);
		Assert.IsNull(new TextDocumentEdit(TestDocumentUris.Of("a.lua"), []).Version);
	}

	[TestMethod]
	public void With_DocumentUri_ChangesOnlyTheUri()
	{
		var original = new TextDocumentEdit(TestDocumentUris.Of("a.lua"), [new TextEdit(default, "replacement")]) { Version = 7 };

		TextDocumentEdit moved = original with { DocumentUri = TestDocumentUris.Of("b.lua") };

		Assert.AreEqual(TestDocumentUris.Of("b.lua").ToString(), moved.DocumentUri.ToString());
		Assert.AreEqual(7L, moved.Version);
		Assert.AreSequenceEqual(original.TextEdits, moved.TextEdits);
		Assert.AreEqual(TestDocumentUris.Of("a.lua").ToString(), original.DocumentUri.ToString());
	}

	[TestMethod]
	public void With_TextEdits_CopiesTheListAndKeepsTheOtherMembers()
	{
		var original = new TextDocumentEdit(TestDocumentUris.Of("a.lua"), []) { Version = 7 };
		var textEdits = new List<TextEdit> { new(default, "replacement") };

		TextDocumentEdit changed = original with { TextEdits = textEdits };

		textEdits.Clear();

		Assert.HasCount(1, changed.TextEdits);
		Assert.AreEqual(7L, changed.Version);
		Assert.IsEmpty(original.TextEdits);
	}

	[TestMethod]
	public void With_NullOrNullElement_Throws()
	{
		var original = new TextDocumentEdit(TestDocumentUris.Of("a.lua"), []);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = original with { DocumentUri = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = original with { TextEdits = null! });
		Assert.ThrowsExactly<ArgumentException>(() => _ = original with { TextEdits = [null!] });
	}

	[TestMethod]
	public void Equals_ValueEqualDistinctSnapshots_AreEqual()
	{
		var first = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]);
		var second = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]);

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_DifferentEdits_AreNotEqual()
	{
		var first = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]);
		var second = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "other")]);

		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void Version_StatesNoneByDefault() => Assert.IsNull(new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), []).Version);

	[TestMethod]
	public void Equals_SameEditsAndVersion_AreEqual()
	{
		var first = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]) { Version = 3 };
		var second = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]) { Version = 3 };

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_SameEditsOtherVersion_AreNotEqual()
	{
		var versioned = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]) { Version = 3 };
		var other = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]) { Version = 4 };
		var unversioned = new TextDocumentEdit(TestDocumentUris.Of("doc.lua"), [new TextEdit(default, "replacement")]);

		Assert.AreNotEqual(versioned, other);
		Assert.AreNotEqual(versioned, unversioned);
	}
}

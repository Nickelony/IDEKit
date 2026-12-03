using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.TextMate.Tests;

/// <summary>Pins what counts as formatting in a resolved <see cref="TokenStyle"/>.</summary>
[TestClass]
public sealed class TokenStyleTests
{
	[TestMethod]
	public void Empty_RequestsNoFormatting()
	{
		Assert.IsFalse(TokenStyle.Empty.HasFormatting);
		Assert.IsNull(TokenStyle.Empty.Foreground);
	}

	[TestMethod]
	public void HasFormatting_ForegroundOnly_IsTrue() =>
		Assert.IsTrue((TokenStyle.Empty with { Foreground = ArgbColor.Black }).HasFormatting);

	[TestMethod]
	public void HasFormatting_BoldOnly_IsTrue() => Assert.IsTrue((TokenStyle.Empty with { IsBold = true }).HasFormatting);

	[TestMethod]
	public void HasFormatting_ItalicOnly_IsTrue() => Assert.IsTrue((TokenStyle.Empty with { IsItalic = true }).HasFormatting);

	[TestMethod]
	public void HasFormatting_UnderlineOnly_IsTrue() => Assert.IsTrue((TokenStyle.Empty with { IsUnderline = true }).HasFormatting);

	[TestMethod]
	public void HasFormatting_StrikethroughOnly_IsTrue() => Assert.IsTrue((TokenStyle.Empty with { IsStrikethrough = true }).HasFormatting);
}

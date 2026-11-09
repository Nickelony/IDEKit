namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class LanguageServerOutputOptionsTests
{
	[TestMethod]
	public void Default_BoundsEveryMemberAtItsPinnedValue()
	{
		LanguageServerOutputOptions options = LanguageServerOutputOptions.Default;

		Assert.AreEqual(1_048_576, options.MaxStandardErrorLineCharacters);
		Assert.AreEqual(67_108_864, options.MaxFrameBytes);
		Assert.AreEqual(65_536, options.MaxLoggedTextCharacters);
	}

	[TestMethod]
	public void LanguageServerClientOptions_ServerOutput_DefaultsToTheDefaultBounds()
	{
		Assert.AreSame(LanguageServerOutputOptions.Default, LanguageServerClientOptions.Default.ServerOutput);
		Assert.AreSame(LanguageServerOutputOptions.Default, new LanguageServerClientOptions().ServerOutput);
	}

	[TestMethod]
	public void LanguageServerClientOptions_ServerOutput_RejectsNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageServerClientOptions { ServerOutput = null! });

	[TestMethod]
	public void EachBound_Null_RemovesTheBound()
	{
		LanguageServerOutputOptions options = LanguageServerOutputOptions.Default with
		{
			MaxStandardErrorLineCharacters = null,
			MaxFrameBytes = null,
			MaxLoggedTextCharacters = null,
		};

		Assert.IsNull(options.MaxStandardErrorLineCharacters);
		Assert.IsNull(options.MaxFrameBytes);
		Assert.IsNull(options.MaxLoggedTextCharacters);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void EachBound_ZeroOrNegative_IsRejected(int value)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerOutputOptions { MaxStandardErrorLineCharacters = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerOutputOptions { MaxFrameBytes = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerOutputOptions { MaxLoggedTextCharacters = value });
	}

	[TestMethod]
	public void EachBound_OneAndTheLargestCount_AreAccepted()
	{
		var options = new LanguageServerOutputOptions
		{
			MaxStandardErrorLineCharacters = 1,
			MaxFrameBytes = int.MaxValue,
			MaxLoggedTextCharacters = 1,
		};

		Assert.AreEqual(1, options.MaxStandardErrorLineCharacters);
		Assert.AreEqual(int.MaxValue, options.MaxFrameBytes);
	}
}

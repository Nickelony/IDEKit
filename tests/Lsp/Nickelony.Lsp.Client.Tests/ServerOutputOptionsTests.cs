namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class ServerOutputOptionsTests
{
	[TestMethod]
	public void Default_BoundsEveryMemberAtItsPinnedValue()
	{
		ServerOutputOptions options = ServerOutputOptions.Default;

		Assert.AreEqual(1_048_576, options.StandardErrorLineCharactersMaximum);
		Assert.AreEqual(67_108_864, options.FrameBytesMaximum);
		Assert.AreEqual(65_536, options.LoggedTextCharactersMaximum);
	}

	[TestMethod]
	public void LanguageServerClientOptions_ServerOutput_DefaultsToTheDefaultBounds()
	{
		Assert.AreSame(ServerOutputOptions.Default, LanguageServerClientOptions.Default.ServerOutput);
		Assert.AreSame(ServerOutputOptions.Default, new LanguageServerClientOptions().ServerOutput);
	}

	[TestMethod]
	public void LanguageServerClientOptions_ServerOutput_RejectsNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageServerClientOptions { ServerOutput = null! });

	[TestMethod]
	public void EachBound_Null_RemovesTheBound()
	{
		ServerOutputOptions options = ServerOutputOptions.Default with
		{
			StandardErrorLineCharactersMaximum = null,
			FrameBytesMaximum = null,
			LoggedTextCharactersMaximum = null,
		};

		Assert.IsNull(options.StandardErrorLineCharactersMaximum);
		Assert.IsNull(options.FrameBytesMaximum);
		Assert.IsNull(options.LoggedTextCharactersMaximum);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void EachBound_ZeroOrNegative_IsRejected(int value)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ServerOutputOptions { StandardErrorLineCharactersMaximum = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ServerOutputOptions { FrameBytesMaximum = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ServerOutputOptions { LoggedTextCharactersMaximum = value });
	}

	[TestMethod]
	public void EachBound_OneAndTheLargestCount_AreAccepted()
	{
		var options = new ServerOutputOptions
		{
			StandardErrorLineCharactersMaximum = 1,
			FrameBytesMaximum = int.MaxValue,
			LoggedTextCharactersMaximum = 1,
		};

		Assert.AreEqual(1, options.StandardErrorLineCharactersMaximum);
		Assert.AreEqual(int.MaxValue, options.FrameBytesMaximum);
	}
}

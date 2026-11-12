namespace Nickelony.Lsp.Lua.Tests;

[TestClass]
public sealed class WorkspaceConventionsTests
{
	[TestMethod]
	public void WatchSpecifications_CoverLuaFilesRecursivelyAndRootConfigurationFiles()
	{
		IReadOnlyList<FileWatchSpecification> specifications = WorkspaceConventions.WatchSpecifications;

		Assert.HasCount(2, specifications);

		// LuaLS serves every on-disk Lua file in the workspace tree, so the Lua pattern is recursive.
		Assert.AreEqual("*.lua", specifications[0].Filter);
		Assert.IsTrue(specifications[0].IncludeSubdirectories);

		// LuaLS loads its settings from the workspace-level configuration file, so the configuration
		// pattern stays in the workspace root.
		Assert.AreEqual(".luarc.*", specifications[1].Filter);
		Assert.IsFalse(specifications[1].IncludeSubdirectories);
	}

	[TestMethod]
	public void ConfigurationFileNames_NameOnlyTheLoadableLuarcFiles()
	{
		// Only the two extensions LuaLS loads refresh the settings: a sidecar, an editor backup, or another format that merely shares
		// the prefix is no name here, so it cannot trigger a workspace/didChangeConfiguration round trip.
		Assert.AreSequenceEqual([".luarc.json", ".luarc.jsonc"], WorkspaceConventions.ConfigurationFileNames);
	}
}

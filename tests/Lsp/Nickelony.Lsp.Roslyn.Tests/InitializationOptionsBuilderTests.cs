using System.Text.Json;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Pins the initialization options that the Roslyn language server receives for each session maximum.
/// </summary>
[TestClass]
public sealed class InitializationOptionsBuilderTests
{
	[TestMethod]
	public void Build_NullMaximum_LeavesTheOptionsEmpty()
	{
		// A null maximum defers to the launch command line, so the payload stays empty.
		JsonElement options = JsonSerializer.SerializeToElement(
			InitializationOptionsBuilder.Build(new RoslynLanguageServerOptions { MaxAutoLoadProjects = null })
		);

		Assert.IsEmpty(options.EnumerateObject());
	}

	[TestMethod]
	public void Build_DefaultOptions_CarryTheDefaultMaximum()
	{
		JsonElement options = JsonSerializer.SerializeToElement(InitializationOptionsBuilder.Build(RoslynLanguageServerOptions.Default));
		Assert.AreEqual(200, options.GetProperty("autoLoadProjects").GetInt32());
	}

	[DataRow(20, DisplayName = "Capped")]
	[DataRow(0, DisplayName = "Disabled")]
	[TestMethod]
	public void Build_MaxAutoLoadProjects_IsCarriedUnderAutoLoadProjects(int maxAutoLoadProjects)
	{
		// Zero disables automatic project loading for the session.
		JsonElement options = JsonSerializer.SerializeToElement(
			InitializationOptionsBuilder.Build(new RoslynLanguageServerOptions { MaxAutoLoadProjects = maxAutoLoadProjects })
		);

		Assert.AreEqual(maxAutoLoadProjects, options.GetProperty("autoLoadProjects").GetInt32());
	}
}

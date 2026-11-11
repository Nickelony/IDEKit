using System.IO;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.Settings.KeyBindings;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the sample's start over a <c>keybindings.json</c> that the key-binding service rejects.</summary>
[STATestClass]
public sealed class SampleKeyBindingsFileTests
{
	private const string UnsupportedVersionJson = """{"version": 99, "commands": []}""";

	private static readonly string s_previousJson = $$"""{"version": {{KeyBindingOverrides.CurrentVersion}}, "commands": []}""";

	[TestMethod]
	public async Task CreateAsync_OverAnUnsupportedSchemaVersion_StartsWithTheDefaultBindings()
	{
		using var directory = new TemporaryDirectory("sample-");
		string path = Path.Combine(directory.Path, SampleFiles.KeyBindingsFileName);
		File.WriteAllText(path, UnsupportedVersionJson);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsNotEmpty(workbench.Commands.KeyBindings.GetDisplayText(SampleCommandIds.Save));
				return Task.CompletedTask;
			}
		);

		Assert.AreEqual(UnsupportedVersionJson, File.ReadAllText(path), "The rejected file stays as the user wrote it.");
	}

	[TestMethod]
	public async Task CreateAsync_OverAFileOfInvalidJson_StartsWithTheDefaultBindings()
	{
		using var directory = new TemporaryDirectory("sample-");
		File.WriteAllText(Path.Combine(directory.Path, SampleFiles.KeyBindingsFileName), "{ not json");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsNotEmpty(workbench.Commands.KeyBindings.GetDisplayText(SampleCommandIds.Save));
				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	[DataRow(UnsupportedVersionJson, "version 99")]
	[DataRow("{ not json", "invalid")]
	[DataRow("null", "JSON value null")]
	public async Task ARejectedFile_SurvivesTheFirstRebindingAndTheResets_AndEachAnswerSaysWhy(string json, string reason)
	{
		using var directory = new TemporaryDirectory("sample-");
		string path = Path.Combine(directory.Path, SampleFiles.KeyBindingsFileName);
		File.WriteAllText(path, json);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleKeyBindings keys = workbench.Commands.KeyBindings;
				string before = keys.GetDisplayText(SampleCommandIds.FindNext);

				string[] answers =
				[
					await keys.RebindAsync(SampleCommandIds.FindNext, "Control+Shift+G"),
					await keys.ResetAsync(SampleCommandIds.FindNext),
					await keys.ResetAllAsync(),
				];

				Assert.AreEqual(before, keys.GetDisplayText(SampleCommandIds.FindNext), "A refused rebinding changes no shortcut.");
				Assert.AreEqual(json, File.ReadAllText(path), "The rejected file stays as the user wrote it.");

				foreach (string answer in answers)
				{
					Assert.Contains(SampleFiles.KeyBindingsFileName, answer);

					Assert.IsTrue(
						answer.Contains(reason, StringComparison.OrdinalIgnoreCase),
						$"The answer does not give the reason '{reason}': {answer}"
					);
				}
			}
		);
	}

	[TestMethod]
	public async Task Save_ReplacesTheFileWholeInsteadOfRewritingItInPlace()
	{
		using var directory = new TemporaryDirectory("sample-");
		string path = Path.Combine(directory.Path, SampleFiles.KeyBindingsFileName);
		File.WriteAllText(path, s_previousJson);

		// A reader that holds the file open keeps seeing the previous bytes when the save swaps in a new file, and sees a rewrite in place.
		using var reader = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite | FileShare.Delete);

		var store = JsonKeyBindingOverrideStore.Create(path);

		Assert.IsTrue(await store.SaveAsync(new KeyBindingOverrides(), CancellationToken.None));

		Assert.AreEqual(s_previousJson, new StreamReader(reader).ReadToEnd());
		Assert.Contains("\"version\"", File.ReadAllText(path));
		Assert.IsEmpty(Directory.GetFiles(directory.Path, "*.tmp"));
	}

	[TestMethod]
	public async Task AFileTheServiceAccepts_TakesTheFirstRebinding()
	{
		using var directory = new TemporaryDirectory("sample-");
		string path = Path.Combine(directory.Path, SampleFiles.KeyBindingsFileName);
		File.WriteAllText(path, $$"""{"version": {{KeyBindingOverrides.CurrentVersion}}, "commands": []}""");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				Assert.IsNull(workbench.Commands.KeyBindings.RejectionNotice);
				Assert.Contains("is bound to", await workbench.Commands.KeyBindings.RebindAsync(SampleCommandIds.FindNext, "Control+Shift+G"));
				Assert.Contains(SampleCommandIds.FindNext, File.ReadAllText(path));
			}
		);
	}
}

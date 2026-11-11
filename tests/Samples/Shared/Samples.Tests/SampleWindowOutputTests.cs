using Microsoft.Extensions.Logging;
using Nickelony.Testing;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers what the libraries log: the warnings and the errors reach the Output tab, and a lower level does not.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleWindowOutputTests
{
	[TestMethod]
	public async Task ALoggedWarning_FromAnyThread_AppearsInTheOutputTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				const string Warning = "textDocument/signatureHelp was answered with error -32603: the server threw";

				// A library logs from a thread of the pool, and the window reads the tab on the UI thread.
				await Task.Run(() => window.Workbench.Logger.LogWarning("{Message}", Warning), TestContext.CancellationToken);

				await SampleTestHost.WaitUntilAsync(() => window.OutputText?.Contains(Warning, StringComparison.Ordinal) == true, "The warning did not reach the Output tab.");

				Assert.Contains($"warning: {Warning}", window.OutputText!);
			}
		);
	}

	[TestMethod]
	public async Task ALoggedErrorWithAnException_NamesTheExceptionInTheOutputTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				window.Workbench.Logger.LogError(new InvalidOperationException("the server is gone"), "The language server stopped");

				Assert.Contains("error: The language server stopped (InvalidOperationException: the server is gone)", window.OutputText!);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ALoggedInformation_StaysOutOfTheOutputTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				window.Workbench.Logger.LogInformation("a routine step");

				Assert.DoesNotContain("a routine step", window.OutputText ?? string.Empty);

				return Task.CompletedTask;
			}
		);
	}

	public required TestContext TestContext { get; set; }
}

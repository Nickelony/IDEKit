using System.Text;

namespace Nickelony.Toolkit.TextFiles.Tests;

/// <summary>Enables the code-pages provider once for the test process.</summary>
/// <remarks>
/// The package does not register the provider itself, so the code-page
/// coverage in this assembly (Windows-1252, Windows-1250, Shift-JIS) performs the same startup step an application
/// does before it reads its first code-page file.
/// </remarks>
[TestClass]
public sealed class CodePagesInitializer
{
	[AssemblyInitialize]
	public static void Initialize(TestContext _) => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
}

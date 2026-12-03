using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>Covers the real registry of the current user with an extension that no program uses.</summary>
[TestClass]
public sealed class UserFileClassStoreTests
{
	[TestMethod]
	[TestCategory("Integration")]
	public void Set_ThenClear_WritesAndRemovesTheAssociationOfTheCurrentUser()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("The registry is a Windows feature.");
			return;
		}

		SetThenClear();
	}

	[SupportedOSPlatform("windows")]
	private static void SetThenClear()
	{
		string extension = $".nk{Guid.NewGuid():N}"[..14];
		var service = new FileAssociationService();
		FileAssociationRequest request = FileAssociationTestHelpers.Request(extension);

		try
		{
			Assert.AreEqual(FileAssociationOutcome.Applied, service.Set(request).Outcome);
			Assert.IsTrue(service.IsAssociatedWith(extension, FileAssociationTestHelpers.Executable));
			Assert.AreEqual(FileAssociationOutcome.Unchanged, service.Set(request).Outcome);

			using (RegistryKey? key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{request.ResolveIdentifier()}\shell\open\command"))
				Assert.AreEqual($"\"{FileAssociationTestHelpers.Executable}\" \"%1\"", key?.GetValue(string.Empty));

			Assert.AreEqual(FileAssociationOutcome.Applied, service.Clear(extension, FileAssociationTestHelpers.Executable).Outcome);
			Assert.IsNull(service.GetAssociatedExecutablePath(extension));
			Assert.AreEqual(FileAssociationOutcome.Unchanged, service.Clear(extension, FileAssociationTestHelpers.Executable).Outcome);
		}
		finally
		{
			_ = service.Clear(extension, FileAssociationTestHelpers.Executable);
		}
	}
}

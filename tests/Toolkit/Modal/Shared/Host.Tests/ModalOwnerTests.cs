#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies how a modal picks its owner when the call names none, from one source for both toolkits.</summary>
[STATestClass]
public sealed class ModalOwnerTests
{
	[TestMethod]
	public void ChooseOwner_NeverTakesAMainWindowThatIsNotShown()
	{
		var main = new Window();

		Assert.IsNull(ModalPresenter.ChooseOwner([main], main));
		Assert.IsNull(ModalPresenter.ChooseOwner([], main));
		Assert.IsNull(ModalPresenter.ChooseOwner([], mainWindow: null));
	}

#if AVALONIA
	[TestMethod]
	public void ChooseOwner_TakesTheMainWindowOnceItIsShown()
	{
		var main = new Window();

		main.Show();

		try
		{
			Assert.AreSame(main, ModalPresenter.ChooseOwner([], main));
		}
		finally
		{
			main.Close();
		}
	}
#endif // AVALONIA
}

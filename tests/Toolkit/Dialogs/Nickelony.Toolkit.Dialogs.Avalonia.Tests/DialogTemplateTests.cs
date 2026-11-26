using Avalonia;
using Avalonia.Markup.Xaml.Templates;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

/// <summary>Verifies how the locator falls back to the data template that the application defines for a view model.</summary>
[STATestClass]
public sealed class DialogTemplateTests
{
	[TestMethod]
	public void AViewModelWithNoRegistration_IsShownThroughTheDataTemplateOfTheApplication()
	{
		var template = new DataTemplate { DataType = typeof(TestDialogViewModel) };

		Application.Current!.DataTemplates.Add(template);

		try
		{
			var locator = new DialogViewLocator();
			var dialog = new TestDialogViewModel();

			Assert.IsTrue(locator.CanLocate(typeof(TestDialogViewModel)));
			Assert.IsFalse(locator.CanLocate(typeof(StubDialogViewModel)));
			Assert.AreSame(dialog, locator.Locate(dialog), "The view model is the content, and the template gives it its look.");
			Assert.IsTrue(locator.IsFramed(typeof(TestDialogViewModel)));
		}
		finally
		{
			_ = Application.Current.DataTemplates.Remove(template);
		}
	}

	[TestMethod]
	public void ATemplateForABaseType_ServesTheViewModelsThatDeriveFromIt()
	{
		var template = new DataTemplate { DataType = typeof(DialogViewModelBase<string>) };

		Application.Current!.DataTemplates.Add(template);

		try
		{
			Assert.IsTrue(new DialogViewLocator().CanLocate(typeof(TestDialogViewModel)));
		}
		finally
		{
			_ = Application.Current.DataTemplates.Remove(template);
		}
	}
}

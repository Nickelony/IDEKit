#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows.Controls;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies the roles that a button carries, from one source for both toolkits.</summary>
[STATestClass]
public sealed class ModalButtonBehaviorTests
{
	[TestMethod]
	public void AButton_HasNoRole_UntilOneIsSet()
	{
		var button = new Button();

		Assert.AreEqual(ModalButtonRoles.None, ModalButtonBehavior.GetRoles(button));
		Assert.IsFalse(button.IsDefault);
		Assert.IsFalse(button.IsCancel);
	}

	[TestMethod]
	[DataRow(ModalButtonRoles.None, false, false)]
	[DataRow(ModalButtonRoles.Default, true, false)]
	[DataRow(ModalButtonRoles.Cancel, false, true)]
	[DataRow(ModalButtonRoles.Default | ModalButtonRoles.Cancel, true, true)]
	public void TheRoles_SetTheDefaultAndTheCancelStateOfTheButton_SoAWindowAnswersEnterAndEscape(
		ModalButtonRoles roles,
		bool isDefault,
		bool isCancel
	)
	{
		var button = new Button();

		ModalButtonBehavior.SetRoles(button, roles);

		Assert.AreEqual(roles, ModalButtonBehavior.GetRoles(button));
		Assert.AreEqual(isDefault, button.IsDefault);
		Assert.AreEqual(isCancel, button.IsCancel);
	}

	[TestMethod]
	public void TheDefaultState_FollowsARoleThatIsCleared()
	{
		var button = new Button();

		ModalButtonBehavior.SetRoles(button, ModalButtonRoles.Default);
		ModalButtonBehavior.SetRoles(button, ModalButtonRoles.None);

		Assert.IsFalse(button.IsDefault);
	}

	[TestMethod]
	public void TheAccessors_RejectANullElement()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ModalButtonBehavior.GetRoles(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => ModalButtonBehavior.SetRoles(null!, ModalButtonRoles.None));
	}
}

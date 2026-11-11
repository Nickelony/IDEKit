namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TransferEffectOperationsTests
{
	private const TransferEffects All = TransferEffects.Move | TransferEffects.Copy | TransferEffects.Link;

	private static readonly TreeListDragCoordinatorOptions s_options = TreeListDragCoordinatorOptions.Default;

	[TestMethod]
	[DataRow(All, InputModifiers.None, TransferEffects.Move, TransferEffects.Move)]
	[DataRow(All, InputModifiers.Control, TransferEffects.Move, TransferEffects.Copy)]
	[DataRow(All, InputModifiers.Control | InputModifiers.Shift, TransferEffects.Move, TransferEffects.Link)]
	[DataRow(TransferEffects.Copy, InputModifiers.None, TransferEffects.Move, TransferEffects.Copy)]
	[DataRow(TransferEffects.Copy, InputModifiers.Control, TransferEffects.Move, TransferEffects.Copy)]
	[DataRow(TransferEffects.Move, InputModifiers.Control, TransferEffects.Move, TransferEffects.Move)]
	[DataRow(TransferEffects.Link, InputModifiers.None, TransferEffects.Copy, TransferEffects.Link)]
	[DataRow(TransferEffects.None, InputModifiers.None, TransferEffects.Move, TransferEffects.None)]
	[DataRow(All, InputModifiers.None, TransferEffects.Copy, TransferEffects.Copy)]
	public void Choose_PicksOneEffect(TransferEffects allowed, InputModifiers modifiers, TransferEffects preferred, TransferEffects expected) =>
		Assert.AreEqual(expected, TransferEffectOperations.Choose(allowed, modifiers, preferred, options: s_options));

	[TestMethod]
	public void Choose_WithTheCopyModifierOfMacOs_UsesAlt()
	{
		TreeListDragCoordinatorOptions options = s_options with { CopyModifier = InputModifiers.Alt };

		Assert.AreEqual(TransferEffects.Copy, TransferEffectOperations.Choose(allowed: All, modifiers: InputModifiers.Alt, preferred: TransferEffects.Move, options));
		Assert.AreEqual(TransferEffects.Move, TransferEffectOperations.Choose(allowed: All, modifiers: InputModifiers.Control, preferred: TransferEffects.Move, options));
	}

	[TestMethod]
	public void Choose_AlwaysReturnsAtMostOneFlag()
	{
		foreach (TransferEffects allowed in Enum.GetValues<TransferEffects>().Concat([All]))
		{
			foreach (InputModifiers modifiers in new[] { InputModifiers.None, InputModifiers.Control, InputModifiers.Shift, InputModifiers.Alt })
			{
				TransferEffects effect = TransferEffectOperations.Choose(allowed, modifiers, preferred: TransferEffects.Move, options: s_options);
				Assert.IsTrue(effect is TransferEffects.None or TransferEffects.Move or TransferEffects.Copy or TransferEffects.Link);
			}
		}
	}

	[TestMethod]
	public void TheDefaultDragOptions_RejectANonPositiveAutoExpandDelay() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_options with { AutoExpandDelay = TimeSpan.Zero });
}

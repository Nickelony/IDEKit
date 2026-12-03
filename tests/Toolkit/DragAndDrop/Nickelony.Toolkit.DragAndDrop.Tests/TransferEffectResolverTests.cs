using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class TransferEffectResolverTests
{
	private const TransferEffects All = TransferEffects.Move | TransferEffects.Copy | TransferEffects.Link;

	private static readonly DragOptions s_options = DragOptions.ForPlatform(isMacOS: false);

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
	public void Resolve_PicksOneEffect(TransferEffects allowed, InputModifiers modifiers, TransferEffects preferred, TransferEffects expected) =>
		Assert.AreEqual(expected, TransferEffectResolver.Resolve(allowed, modifiers, preferred, options: s_options));

	[TestMethod]
	public void ForPlatform_CopiesWithControlEverywhereButMacOs_WhereItCopiesWithOption()
	{
		Assert.AreEqual(InputModifiers.Control, DragOptions.ForPlatform(isMacOS: false).CopyModifiers);
		Assert.AreEqual(InputModifiers.Alt, DragOptions.ForPlatform(isMacOS: true).CopyModifiers);
		Assert.AreEqual(DragOptions.ForPlatform(OperatingSystem.IsMacOS()), DragOptions.Default);
	}

	[TestMethod]
	public void ANewOptionsRecord_CopiesWithTheKeyOfThePlatformWhateverItOverrides()
	{
		DragOptions overridden = new() { ItemCountFormat = new PluralText("de", "{0} things") };

		Assert.AreEqual(DragOptions.GetCopyModifiers(OperatingSystem.IsMacOS()), overridden.CopyModifiers);
		Assert.AreEqual(DragOptions.Default.CopyModifiers, overridden.CopyModifiers);
	}

	[TestMethod]
	public void Resolve_WithTheCopyModifiersOfMacOs_UsesAlt()
	{
		var options = DragOptions.ForPlatform(isMacOS: true);

		Assert.AreEqual(
			TransferEffects.Copy,
			TransferEffectResolver.Resolve(allowed: All, modifiers: InputModifiers.Alt, preferred: TransferEffects.Move, options)
		);

		Assert.AreEqual(
			TransferEffects.Move,
			TransferEffectResolver.Resolve(allowed: All, modifiers: InputModifiers.Control, preferred: TransferEffects.Move, options)
		);
	}

	[TestMethod]
	public void Resolve_AlwaysReturnsAtMostOneFlag()
	{
		foreach (TransferEffects allowed in Enum.GetValues<TransferEffects>().Concat([All]))
		{
			foreach (InputModifiers modifiers in new[] { InputModifiers.None, InputModifiers.Control, InputModifiers.Shift, InputModifiers.Alt })
			{
				TransferEffects effect = TransferEffectResolver.Resolve(allowed, modifiers, preferred: TransferEffects.Move, options: s_options);
				Assert.IsTrue(effect is TransferEffects.None or TransferEffects.Move or TransferEffects.Copy or TransferEffects.Link);
			}
		}
	}

	[TestMethod]
	public void TheDefaultDragOptions_RejectANonPositiveAutoExpandDelay() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_options with { AutoExpandDelay = TimeSpan.Zero });
}

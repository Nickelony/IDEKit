using System.Globalization;
using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DragOptionsTests
{
	[TestMethod]
	public void ItemCountFormat_Default_WordsEveryCountInEnglish()
	{
		PluralText forms = DragOptions.Default.ItemCountFormat;

		Assert.AreEqual("1 item", forms.Format(1, CultureInfo.InvariantCulture));
		Assert.AreEqual("2 items", forms.Format(2, CultureInfo.InvariantCulture));
		Assert.AreEqual("25 items", forms.Format(25, CultureInfo.InvariantCulture));
	}

	[TestMethod]
	public void ItemCountFormat_Default_IsEnglishWhateverTheCultureOfTheHostIs()
	{
		PluralText forms = DragOptions.Default.ItemCountFormat;

		Assert.AreEqual("en", forms.LanguageTag);
		Assert.AreEqual("21 items", forms.Format(21, CultureInfo.GetCultureInfo("ru-RU")));
		Assert.AreEqual("2 items", forms.Format(2, CultureInfo.GetCultureInfo("fil-PH")));
	}

	[TestMethod]
	public void ItemCountFormat_WithTheNameOfTheCount_IsKept() =>
		Assert.AreEqual("{0} Dateien", (DragOptions.Default with { ItemCountFormat = new PluralText("de", "{0} Dateien") }).ItemCountFormat.Other);

	[TestMethod]
	public void ItemCountFormat_WithNoCountAtAll_IsKept() =>
		Assert.AreEqual("Mehrere Dateien", (DragOptions.Default with { ItemCountFormat = new PluralText("de", "Mehrere Dateien") }).ItemCountFormat.Other);

	[TestMethod]
	public void ItemCountFormat_NamingAnArgumentTheCallDoesNotSupply_IsRefused()
	{
		ArgumentException refusal = Assert.ThrowsExactly<ArgumentException>(() =>
			DragOptions.Default with
			{
				ItemCountFormat = new PluralText("de", "{1} Dateien"),
			}
		);

		Assert.AreEqual(nameof(DragOptions.ItemCountFormat), refusal.ParamName);
	}

	[TestMethod]
	public void ItemCountFormat_WithABadFormInOneForm_IsRefusedAndNamesTheForm()
	{
		ArgumentException refusal = Assert.ThrowsExactly<ArgumentException>(() =>
			DragOptions.Default with
			{
				ItemCountFormat = new PluralText("de", "{0} Dateien") { Few = "{0 Dateien" },
			}
		);

		Assert.Contains("few", refusal.Message);
	}

	[TestMethod]
	public void ItemCountFormat_ThatIsNoCompositeFormat_IsRefused() =>
		Assert.ThrowsExactly<ArgumentException>(() => DragOptions.Default with { ItemCountFormat = new PluralText("de", "{0 Dateien") });

	[TestMethod]
	public void ItemCountFormat_AssignedNull_IsRefused() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => DragOptions.Default with { ItemCountFormat = null! });
}

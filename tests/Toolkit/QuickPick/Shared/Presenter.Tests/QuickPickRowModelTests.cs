using Nickelony.Toolkit.FuzzyMatching;

#if AVALONIA
namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.QuickPick.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies what a row model hands to the template of a row: the text of each kind, the runs at the highlight ranges,
/// a text that is empty as <see langword="null"/>, the states, and an icon that the hook resolves
/// once and on first read.
/// </summary>
[STATestClass]
public sealed class QuickPickRowModelTests
{
	[TestMethod]
	public void AnItem_ReadsItsLabelAndItsOptionalTexts()
	{
		var item = new QuickPickItem("save", "Save File")
		{
			Description = "File",
			Detail = "Writes the document",
			TrailingText = "Ctrl+S",
		};

		var model = new QuickPickRowModel(QuickPickRow.ForItem(item), resolveIcon: null);

		Assert.AreEqual(QuickPickRowKind.Item, model.Kind);
		Assert.AreEqual("Save File", model.Text);
		Assert.AreEqual("File", model.Description);
		Assert.AreEqual("Writes the document", model.Detail);
		Assert.AreEqual("Ctrl+S", model.TrailingText);
		Assert.AreEqual("Save File, File, Ctrl+S", model.AccessibleName);
		Assert.AreSame(item, model.Row.Item);
	}

	[TestMethod]
	public void AnEmptyText_ReadsAsNull_SoATemplateHidesItsElement()
	{
		var item = new QuickPickItem("a", "alpha")
		{
			Description = string.Empty,
			Detail = string.Empty,
			TrailingText = string.Empty,
		};

		var model = new QuickPickRowModel(QuickPickRow.ForItem(item), resolveIcon: null);

		Assert.IsNull(model.Description);
		Assert.IsNull(model.Detail);
		Assert.IsNull(model.TrailingText);
		Assert.IsEmpty(model.DescriptionRuns);
	}

	[TestMethod]
	public void ASeparatorAndAMessage_ReadTheirTextAndNoItemState()
	{
		var separator = new QuickPickRowModel(QuickPickRow.ForSeparator("Files (2)"), resolveIcon: null);
		var message = new QuickPickRowModel(QuickPickRow.ForMessage("No matching results"), resolveIcon: null);

		Assert.AreEqual(QuickPickRowKind.Separator, separator.Kind);
		Assert.AreEqual("Files (2)", separator.Text);
		Assert.AreEqual(QuickPickRowKind.Message, message.Kind);
		Assert.AreEqual("No matching results", message.Text);

		foreach (QuickPickRowModel model in new[] { separator, message })
		{
			Assert.IsNull(model.Description);
			Assert.IsNull(model.Icon);
			Assert.IsFalse(model.IsDeprecated);
			Assert.IsFalse(model.IsDisabled);
		}
	}

	[TestMethod]
	public void TheRuns_CutTheLabelAndTheDescriptionAtTheirHighlightRanges()
	{
		var item = new QuickPickItem("fd", "Format Document")
		{
			Description = "Edit",
			LabelHighlights = [new MatchRange(0, 1), new MatchRange(7, 3)],
			DescriptionHighlights = [new MatchRange(1, 2)],
		};

		var model = new QuickPickRowModel(QuickPickRow.ForItem(item), resolveIcon: null);

		Assert.AreSequenceEqual([new HighlightRun("F", true), new HighlightRun("ormat ", false), new HighlightRun("Doc", true), new HighlightRun("ument", false)], model.TextRuns);
		Assert.AreSequenceEqual([new HighlightRun("E", false), new HighlightRun("di", true), new HighlightRun("t", false)], model.DescriptionRuns);

		IReadOnlyList<HighlightRun> first = model.TextRuns;

		Assert.AreSame(first, model.TextRuns, "The runs are cut once.");
	}

	[TestMethod]
	public void TheStates_FollowTheItem()
	{
		var deprecated = new QuickPickRowModel(QuickPickRow.ForItem(new QuickPickItem("a", "a") { IsDeprecated = true }), resolveIcon: null);
		var disabled = new QuickPickRowModel(QuickPickRow.ForItem(new QuickPickItem("b", "b") { IsEnabled = false }), resolveIcon: null);
		var plain = new QuickPickRowModel(QuickPickRow.ForItem(new QuickPickItem("c", "c")), resolveIcon: null);

		Assert.IsTrue(deprecated.IsDeprecated);
		Assert.IsFalse(deprecated.IsDisabled);
		Assert.IsTrue(disabled.IsDisabled);
		Assert.IsFalse(plain.IsDeprecated);
		Assert.IsFalse(plain.IsDisabled);
	}

	[TestMethod]
	public void TheIcon_IsResolvedOnFirstReadAndOnlyOnce()
	{
		var image = TestQuickPickInput.CreateImage();
		var requested = new List<string>();

		var withIcon = new QuickPickRowModel(
			QuickPickRow.ForItem(new QuickPickItem("a", "a") { IconKey = "file" }),

			resolveIcon: key =>
			{
				requested.Add(key);
				return image;
			}
		);

		Assert.IsEmpty(requested, "The hook waits for a template to read the icon.");
		Assert.AreSame(image, withIcon.Icon);
		Assert.AreSame(image, withIcon.Icon);
		Assert.AreSequenceEqual(["file"], requested);
	}

	[TestMethod]
	public void TheIcon_OfAnItemWithoutAnIconKeyOrWithoutAHook_IsNull()
	{
		var withoutKey = new QuickPickRowModel(
			QuickPickRow.ForItem(new QuickPickItem("a", "a")),
			_ => throw new InvalidOperationException("No icon key.")
		);

		var withoutHook = new QuickPickRowModel(QuickPickRow.ForItem(new QuickPickItem("b", "b") { IconKey = "file" }), resolveIcon: null);

		Assert.IsNull(withoutKey.Icon);
		Assert.IsNull(withoutHook.Icon);
	}

	[TestMethod]
	public void TheConstructor_NeedsNoIconHook_AndRejectsANullRow()
	{
		var model = new QuickPickRowModel(QuickPickRow.ForItem(new QuickPickItem("a", "a") { IconKey = "file" }));

		Assert.IsNull(model.Icon);
		_ = Assert.Throws<ArgumentNullException>(() => new QuickPickRowModel(null!));
	}
}

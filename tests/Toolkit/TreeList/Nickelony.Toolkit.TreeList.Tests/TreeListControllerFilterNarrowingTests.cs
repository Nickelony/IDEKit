namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// Pins the filter that a longer text narrows: it shows what a text typed in one go shows, and it reads the labels of the rows that the
/// text before it kept and no others.
/// </summary>
[TestClass]
public sealed class TreeListControllerFilterNarrowingTests
{
	private static List<FakeNode> BuildRoots() =>
		[
			.. Enumerable
				.Range(0, 60)
				.Select(root =>
					TreeListTestHost.Folder(
						$"root{root}",
						TreeListTestHost.Folder(
							$"src{root}",
							[.. Enumerable.Range(0, 5).Select(child => TreeListTestHost.File($"r{root}-c{child}.cs"))]
						),
						TreeListTestHost.File($"readme{root}.md")
					)
				),
		];

	private sealed class CountingHost : IDisposable
	{
		public CountingHost(List<FakeNode> roots)
		{
			Roots = roots;

			Source = new DelegateTreeListSource<FakeNode, string>(
				getKey: node => node.Name,
				getRoots: () => Roots,
				getChildren: node => node.Children,
				keyComparer: StringComparer.Ordinal
			);

			Controller = new TreeListController<FakeNode, string>(
				Source,

				hooks: new TreeListControllerHooks<FakeNode>
				{
					DescribeItem = node =>
					{
						LabelReads++;
						return new TreeListItemDescriptor(node.Name) { IsContainer = node.IsFolder };
					},
				},

				dispatcher: new SynchronizationContextDispatcher()
			);
		}

		public List<FakeNode> Roots { get; }

		public DelegateTreeListSource<FakeNode, string> Source { get; }

		public TreeListController<FakeNode, string> Controller { get; }

		public int LabelReads { get; private set; }

		public string[] Rows() =>
			[
				.. Controller
					.GetRows(0, Controller.RowCount)
					.Select(row => $"{new string(' ', row.Depth)}{row.Descriptor.Label}|{string.Join(',', row.MatchRanges.Select(range => $"{range.Offset}+{range.Length}"))}"),
			];

		public void Dispose() => Controller.Dispose();
	}

	[TestMethod]
	public void AnExtendedText_ReadsOnlyTheLabelsOfTheRowsThatMatchedBefore()
	{
		using var host = new CountingHost(BuildRoots());

		host.Controller.SetFilterText("r1");

		int kept = host.Controller.RowCount;
		int readBefore = host.LabelReads;

		Assert.IsGreaterThan(300, readBefore, "The first text reads the label of every node of the tree.");

		host.Controller.SetFilterText("r12");

		Assert.IsLessThanOrEqualTo(kept, host.LabelReads - readBefore);
		Assert.IsLessThan(readBefore / 2, host.LabelReads - readBefore);
	}

	[TestMethod]
	[DataRow(TreeListFilterMode.Substring, new[] { "r", "r1", "r12", "r12-", "r12-c", "r12-c3" })]
	[DataRow(TreeListFilterMode.Substring, new[] { "R", "R1", "r1x", "r1xy" })]
	[DataRow(TreeListFilterMode.Substring, new[] { "read", "readme", "readme4", "readme4." })]
	[DataRow(TreeListFilterMode.Fuzzy, new[] { "r", "r1", "r12", "r12c", "r12c3" })]
	[DataRow(TreeListFilterMode.Fuzzy, new[] { "c", "c3", "c3 r", "c3 r5", "c3 r5 cs" })]
	[DataRow(TreeListFilterMode.Fuzzy, new[] { "sr", "src", "src1", "src1*", "src1 c" })]
	public void TypingATextOneCharacterAtATime_ShowsWhatTheWholeTextShowsAtOnce(TreeListFilterMode mode, string[] steps)
	{
		using var typed = new CountingHost(BuildRoots());
		using var pasted = new CountingHost(BuildRoots());

		typed.Controller.SetFilterMode(mode);
		pasted.Controller.SetFilterMode(mode);

		foreach (string step in steps)
		{
			typed.Controller.SetFilterText(step);

			// Another controller that never saw the earlier texts builds the rows from the tree.
			pasted.Controller.ClearFilter();
			pasted.Controller.SetFilterText(step);

			Assert.AreSequenceEqual(pasted.Rows(), typed.Rows(), $"The text '{step}'.");
		}
	}

	[TestMethod]
	public void AShorterText_ShowsTheRowsThatTheLongerOneHid()
	{
		using var host = new CountingHost(BuildRoots());

		host.Controller.SetFilterText("r12-c3");

		Assert.AreEqual(3, host.Controller.RowCount);

		host.Controller.SetFilterText("r12");

		// The folder, its source folder and the five files of the source folder, which all start with the text.
		Assert.AreEqual(1 + 1 + 5, host.Controller.RowCount);
	}

	[TestMethod]
	public void ATreeThatChangedSinceTheLastText_IsWalkedAgain_SoALongerTextFindsTheNewRow()
	{
		using var host = new CountingHost(BuildRoots());

		host.Controller.SetFilterText("r1");

		host.Roots[7].Children[0].Children.Add(TreeListTestHost.File("r12-new.cs"));
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		host.Controller.SetFilterText("r12-n");

		Assert.AreSequenceEqual(["root7", " src7", "  r12-new.cs"], host.Rows().Select(row => row.Split('|')[0]).ToArray());
	}

	[TestMethod]
	public void ANewMode_BuildsTheRowsAgain_BecauseTheTwoModesMatchDifferently()
	{
		using var host = new CountingHost(BuildRoots());
		using var fuzzy = new CountingHost(BuildRoots());

		fuzzy.Controller.SetFilterMode(TreeListFilterMode.Fuzzy);
		fuzzy.Controller.SetFilterText("r12");

		host.Controller.SetFilterText("r12");
		host.Controller.SetFilterMode(TreeListFilterMode.Fuzzy);

		Assert.IsGreaterThan(0, fuzzy.Controller.RowCount);
		Assert.AreSequenceEqual(fuzzy.Rows(), host.Rows());
	}

	[TestMethod]
	public void AClosedFilter_ForgetsTheTextBeforeIt_SoTheNextTextWalksTheTreeAgain()
	{
		using var host = new CountingHost(BuildRoots());

		host.Controller.SetFilterText("r1");
		host.Controller.ClearFilter();
		host.Controller.SetFilterText("r12");

		string[] reopened = host.Rows();

		using var fresh = new CountingHost(BuildRoots());

		fresh.Controller.SetFilterText("r12");

		Assert.AreSequenceEqual(fresh.Rows(), reopened);
	}
}

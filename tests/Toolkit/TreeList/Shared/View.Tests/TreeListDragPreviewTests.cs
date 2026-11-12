#if AVALONIATREELIST
using Avalonia.Controls;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows.Controls;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST

/// <summary>Covers how the drag preview asks the system where the pointer is, and what it follows when the system does not say.</summary>
[STATestClass]
#if !AVALONIATREELIST
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListDragPreviewTests
{
	private sealed class ScriptedReader(bool answers)
	{
		public int Calls { get; private set; }

		public bool Read(object handle, out double screenX, out double screenY)
		{
			Calls++;

			screenX = 120.0;
			screenY = 80.0;

			return answers;
		}
	}

	[TestMethod]
	public void AShownPreview_AsksTheSystemWhereThePointerIsOnEveryMove_UntilItIsClosed()
	{
		ScriptedReader reader = new(answers: true);
		TreeListDragPreview preview = new(reader.Read);

		preview.Show(new Border(), "3 items", TreeListTheme.Light);

		Assert.IsNotNull(preview.Handle);
		Assert.AreEqual(1, reader.Calls, "Showing the preview places it once.");

		preview.Move();
		preview.Move();

		Assert.AreEqual(3, reader.Calls);

		preview.Close();
		preview.Move();

		Assert.IsNull(preview.Handle);
		Assert.AreEqual(3, reader.Calls, "A closed preview reads nothing.");
	}

	[TestMethod]
	public void APreviewWhoseSystemReportsNoPosition_SurvivesAMoveBeforeAnyPositionWasSeen()
	{
		ScriptedReader reader = new(answers: false);
		TreeListDragPreview preview = new(reader.Read);

		preview.Show(new Border(), "3 items", TreeListTheme.Light);
		preview.Move();
		preview.HandleSeen(40.0, 30.0);
		preview.Close();

		Assert.AreEqual(3, reader.Calls);
		Assert.IsNull(preview.Handle);
	}
}

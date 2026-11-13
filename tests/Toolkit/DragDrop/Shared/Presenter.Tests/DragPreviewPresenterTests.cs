#if AVALONIADRAGDROP
using Avalonia.Controls;
using Avalonia.Media;

namespace Nickelony.Toolkit.DragDrop.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.Toolkit.DragDrop.Wpf.Tests;

#endif // AVALONIADRAGDROP

/// <summary>Covers how the drag preview asks the system where the pointer is, and what it follows when the system does not say.</summary>
[STATestClass]
#if !AVALONIADRAGDROP
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DragPreviewPresenterTests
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
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), text: "3 items", background: Brushes.Black, foreground: Brushes.White);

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
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), text: "3 items", background: Brushes.Black, foreground: Brushes.White);
		preview.Move();
		preview.HandleSeen(40.0, 30.0);
		preview.Close();

		Assert.AreEqual(3, reader.Calls);
		Assert.IsNull(preview.Handle);
	}

	[TestMethod]
	public void AShownPreview_ClosesTheEarlierOne()
	{
		ScriptedReader reader = new(answers: true);
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), text: "first", background: Brushes.Black, foreground: Brushes.White);
		object first = preview.Handle!;

		preview.Show(owner: new Border(), text: "second", background: Brushes.Black, foreground: Brushes.White);

		Assert.AreNotSame(first, preview.Handle);

		preview.Close();
	}

	[TestMethod]
	public void Show_RejectsMissingArguments()
	{
		DragPreviewPresenter preview = new();

		Assert.ThrowsExactly<ArgumentNullException>(() => preview.Show(owner: null!, text: "text", background: Brushes.Black, foreground: Brushes.White));
		Assert.ThrowsExactly<ArgumentNullException>(() => preview.Show(owner: new Border(), text: null!, background: Brushes.Black, foreground: Brushes.White));
		Assert.ThrowsExactly<ArgumentNullException>(() => preview.Show(owner: new Border(), text: "text", background: null!, foreground: Brushes.White));
		Assert.ThrowsExactly<ArgumentNullException>(() => preview.Show(owner: new Border(), text: "text", background: Brushes.Black, foreground: null!));
	}
}

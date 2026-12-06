using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using AvaloniaDragDrop = Avalonia.Input.DragDrop;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

[TestClass]
public sealed class SystemDragTests
{
	private static DataTransfer CreateData(string descriptor)
	{
		DataTransfer data = new();

		data.Add(DataTransferItem.Create(DataFormat.CreateStringApplicationFormat(DragHub.DescriptorFormatName), descriptor));
		data.Add(DataTransferItem.CreateText("dragged text"));

		return data;
	}

	// The headless platform returns nothing, so the effect is read where the system would read it: on the event, after the target handled it.
	private static List<DragDropEffects> RecordEffects(HostWindow window)
	{
		List<DragDropEffects> effects = [];

		window.AddHandler(AvaloniaDragDrop.DragEnterEvent, (_, e) => effects.Add(e.DragEffects), handledEventsToo: true);
		window.AddHandler(AvaloniaDragDrop.DragOverEvent, (_, e) => effects.Add(e.DragEffects), handledEventsToo: true);
		window.AddHandler(AvaloniaDragDrop.DropEvent, (_, e) => effects.Add(e.DragEffects), handledEventsToo: true);

		return effects;
	}

	[TestMethod]
	public void AnAttachedTarget_ReadsTheDragIntoADropInput_AndHandsBackTheEffectOfTheCallback()
	{
		Border target = new() { Background = Brushes.Transparent };

		List<DropInput> over = [];
		List<DropInput> dropped = [];

		int left = 0;

		_ = SystemDrag.AttachTarget(
			target,

			dragOver: input =>
			{
				over.Add(input);
				return TransferEffects.Copy;
			},

			dragLeave: () => left++,

			drop: input =>
			{
				dropped.Add(input);
				return TransferEffects.Move;
			}
		);

		using HostWindow window = new()
		{
			Width = 200.0,
			Height = 100.0,
			Content = target,
		};

		window.Show();

		List<DragDropEffects> effects = RecordEffects(window);
		DragDropEffects allowed = DragDropEffects.Move | DragDropEffects.Copy;

		window.DragDrop(
			point: new Point(20.0, 10.0),
			type: RawDragEventType.DragEnter,
			data: CreateData("descriptor"),
			effects: allowed,
			modifiers: RawInputModifiers.Control
		);

		window.DragDrop(
			point: new Point(30.0, 12.0),
			type: RawDragEventType.DragOver,
			data: CreateData("descriptor"),
			effects: allowed,
			modifiers: RawInputModifiers.Control
		);

		Assert.AreSequenceEqual([DragDropEffects.Copy, DragDropEffects.Copy], effects);
		Assert.HasCount(2, over);

		Assert.AreEqual("descriptor", over[1].DescriptorText);
		Assert.AreEqual("dragged text", over[1].Text);
		Assert.IsEmpty(over[1].FilePaths);
		Assert.AreEqual(30.0, over[1].X);
		Assert.AreEqual(12.0, over[1].Y);
		Assert.AreEqual(InputModifiers.Primary, over[1].Modifiers);
		Assert.AreEqual(TransferEffects.Move | TransferEffects.Copy, over[1].AllowedEffects);

		window.DragDrop(
			point: new Point(30.0, 12.0),
			type: RawDragEventType.Drop,
			data: CreateData("descriptor"),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		Assert.AreEqual(DragDropEffects.Move, effects[^1]);
		Assert.HasCount(1, dropped);
		Assert.AreEqual(InputModifiers.None, dropped[0].Modifiers);
	}

	[TestMethod]
	public void AnAttachedTarget_ReportsALeave()
	{
		Border target = new() { Background = Brushes.Transparent };
		int left = 0;

		_ = SystemDrag.AttachTarget(target, dragOver: _ => TransferEffects.Move, dragLeave: () => left++, drop: _ => TransferEffects.Move);

		using HostWindow window = new()
		{
			Width = 200.0,
			Height = 100.0,
			Content = target,
		};

		window.Show();

		window.DragDrop(
			point: new Point(20.0, 10.0),
			type: RawDragEventType.DragEnter,
			data: CreateData("d"),
			effects: DragDropEffects.Move,
			modifiers: RawInputModifiers.None
		);

		window.DragDrop(
			point: new Point(20.0, 10.0),
			type: RawDragEventType.DragLeave,
			data: CreateData("d"),
			effects: DragDropEffects.Move,
			modifiers: RawInputModifiers.None
		);

		Assert.AreEqual(1, left);
	}

	[TestMethod]
	public void ADragOverAllowingSeveralEffects_IsAnsweredWithTheOneEffectOfTheCallback()
	{
		Border target = new() { Background = Brushes.Transparent };

		_ = SystemDrag.AttachTarget(target, dragOver: _ => TransferEffects.Link, dragLeave: () => { }, drop: _ => TransferEffects.None);

		using HostWindow window = new()
		{
			Width = 200.0,
			Height = 100.0,
			Content = target,
		};

		window.Show();

		List<DragDropEffects> effects = RecordEffects(window);

		window.DragDrop(
			point: new Point(20.0, 10.0),
			type: RawDragEventType.DragEnter,
			data: CreateData("d"),
			effects: DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link,
			modifiers: RawInputModifiers.None
		);

		Assert.AreSequenceEqual([DragDropEffects.Link], effects);
	}

	[TestMethod]
	public async Task StartAsync_WithoutThePressEventOfThePointer_StartsNoDrag()
	{
		DragSession session = new DragSourceCoordinator(new DragHub(), new TestSourcePolicy())
			.StartDrag(source: "list", items: ["x"], itemType: typeof(string), firstItemLabel: "x")!
			.Session;

		SystemDragRequest request = new(session, DescriptorText: "descriptor", FilePaths: [], AllowedEffects: TransferEffects.Move, Label: "x");

		TransferEffects effect = await SystemDrag.StartAsync(new Border(), triggerEvent: null, request);

		Assert.AreEqual(TransferEffects.None, effect);
	}

	[TestMethod]
	public void StartAsync_WithAnEventThatIsNoPointerPress_ThrowsAtOnceInsteadOfStartingNoDrag()
	{
		DragSession session = new DragSourceCoordinator(new DragHub(), new TestSourcePolicy())
			.StartDrag(source: "list", items: ["x"], itemType: typeof(string), firstItemLabel: "x")!
			.Session;

		SystemDragRequest request = new(session, DescriptorText: "descriptor", FilePaths: [], AllowedEffects: TransferEffects.Move, Label: "x");

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => _ = SystemDrag.StartAsync(new Border(), triggerEvent: "not a press", request));

		Assert.AreEqual("triggerEvent", exception.ParamName);
	}

	[TestMethod]
	public void SystemDrag_RejectsMissingArguments()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: null!, dragOver: _ => TransferEffects.None, dragLeave: () => { }, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), dragOver: null!, dragLeave: () => { }, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), dragOver: _ => TransferEffects.None, dragLeave: null!, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), dragOver: _ => TransferEffects.None, dragLeave: () => { }, drop: null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = SystemDrag.StartAsync(null!, triggerEvent: null, null!));
	}

	private sealed class TestSourcePolicy : IDragSourcePolicy
	{
		public string SourceKind => "things";

		public IReadOnlyList<object> GetItems(DragSourceRequest request) => request.Items;

		public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => TransferEffects.Move;

		public string? GetDragLabel(IReadOnlyList<object> items) => null;

		public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => [];

		public void OnDragCompleted(DragSession session, TransferResult result) { }
	}
}

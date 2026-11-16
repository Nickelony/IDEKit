using System.Collections;
using System.Collections.ObjectModel;
using System.IO;
using Nickelony.Toolkit.DragAndDrop;

namespace Nickelony.Samples;

/// <summary>
/// The plain lists that reorder and exchange items through the drag and drop behavior with no list code:
/// a shelf of models that also takes files from the file manager, a spare list that trades models with the shelf,
/// and a list of build steps whose policy keeps each step inside its phase.
/// </summary>
/// <remarks>
/// <para>
/// The shelf and the spare list drag models as the reference
/// list of the asset bins does, so a model dropped on the slots is copied into them, and the models of the reference
/// list drop on the shelf. The lists change their collections through the hooks of <see cref="ListDropOptions"/>,
/// which call <see cref="ObservableCollection{T}.Move"/> so a reorder raises one change.
/// </para>
/// <para>
/// The policies are the same objects for the sample heads, which set them on a list box with the attached properties.
/// </para>
/// </remarks>
internal sealed class SampleDragListSet
{
	private readonly ListDropOptions _modelOptions = ListDropOptions.Default with { CloneItem = static model => model, Move = MoveIn<SampleModel> };
	private readonly ListDropOptions _stepOptions = ListDropOptions.Default with { Move = MoveIn<SampleStep> };
	private readonly ListDropOptions _outlineOptions = ListDropOptions.Default with { Move = MoveIn<object> };

	internal SampleDragListSet()
	{
		Shelf = [new(20, "Lara"), new(21, "Wolf"), new(22, "Bear")];
		Spare = [new(30, "Crow"), new(31, "Raven")];

		Steps =
		[
			new("Compile", "Restore"),
			new("Compile", "Build"),
			new("Test", "Unit tests"),
			new("Test", "Integration tests"),
			new("Pack", "Package"),
		];

		Inbox = [new(50, "Fox"), new(51, "Owl")];

		SampleGroup heroes = new("Heroes");
		SampleGroup animals = new("Animals");

		heroes.Children.Add(new SampleModel(40, "Panther"));
		heroes.Children.Add(new SampleModel(41, "Hawk"));
		animals.Children.Add(new SampleModel(42, "Lynx"));

		Outline = [heroes, animals, new SampleGroup("Empty group"), new SampleModel(43, "Loose model")];

		ModelSource = new ListDragSourcePolicy(SampleAssetBins.ModelsKind, _modelOptions);
		OutlineSource = new ListDragSourcePolicy("outline", _outlineOptions);
		OutlineDrop = new ListDropPolicy<object>(_outlineOptions);
		InboxDrop = new ListDropPolicy<SampleModel>(_modelOptions);
		ShelfDrop = new ShelfDropPolicy(new ListDropPolicy<SampleModel>(_modelOptions), Shelf);
		SpareDrop = new ListDropPolicy(_modelOptions);
		StepDrop = new StepDropPolicy(new ListDropPolicy(_stepOptions));
	}

	/// <summary>The models of the shelf, which a drop of a file from the file manager adds to.</summary>
	internal ObservableCollection<SampleModel> Shelf { get; }

	/// <summary>The models of the spare list.</summary>
	internal ObservableCollection<SampleModel> Spare { get; }

	/// <summary>The build steps, in the order they run.</summary>
	internal ObservableCollection<SampleStep> Steps { get; }

	/// <summary>
	/// The models that wait outside the groups of the tree, which the tree takes models from and gives models to.
	/// </summary>
	internal ObservableCollection<SampleModel> Inbox { get; }

	/// <summary>The top level of the tree of groups, which holds groups and models.</summary>
	internal ObservableCollection<object> Outline { get; }

	/// <summary>The source policy of the tree of groups, which moves a node and copies none.</summary>
	internal IDragSourcePolicy OutlineSource { get; }

	/// <summary>
	/// The drop policy of every list of the tree: a node lands before, after or inside another, and a model
	/// of the inbox lands there too.
	/// </summary>
	internal IDropPolicy OutlineDrop { get; }

	/// <summary>The drop policy of the inbox: models of the tree and of the lists.</summary>
	internal IDropPolicy InboxDrop { get; }

	/// <summary>
	/// The source policy of the shelf and the spare list, whose items are models that the slots accept.
	/// </summary>
	internal IDragSourcePolicy ModelSource { get; }

	/// <summary>The drop policy of the shelf: models of any list or tree, and files.</summary>
	internal IDropPolicy ShelfDrop { get; }

	/// <summary>The drop policy of the spare list: models of a list of the same type.</summary>
	internal IDropPolicy SpareDrop { get; }

	/// <summary>
	/// The drop policy of the build steps, which refuses a drop that would move a step out of its phase.
	/// </summary>
	internal IDropPolicy StepDrop { get; }

	private static void MoveIn<T>(IList list, int from, int to) => ((ObservableCollection<T>)list).Move(from, to);

	// The policy of the shelf is the policy of the models, and the files of a drop from the file manager become models of the shelf.
	private sealed class ShelfDropPolicy(ListDropPolicy<SampleModel> models, ObservableCollection<SampleModel> shelf) : IDropPolicy
	{
		public DropDecision Decide(DropRequest request)
		{
			if (!HasOnlyFiles(request))
				return models.Decide(request);

			return request.TargetList is null
				? DropDecision.Reject()
				: DropDecision.Accept(TransferEffects.Copy) with
				{
					Hint = $"Add {request.Payload.Files.Count} {(request.Payload.Files.Count == 1 ? "file" : "files")} to the shelf",
				};
		}

		public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
		{
			if (!HasOnlyFiles(request))
				return models.DropAsync(request, decision, cancellationToken);

			int index = Math.Clamp(request.InsertIndex, 0, shelf.Count);
			int id = shelf.Count == 0 ? 100 : shelf.Max(model => model.Id) + 1;

			List<object> added = [];

			foreach (string path in request.Payload.Files)
			{
				SampleModel model = new(id++, Path.GetFileName(path));

				shelf.Insert(index++, model);
				added.Add(model);
			}

			return Task.FromResult(TransferResult.Completed(TransferEffects.Copy, added));
		}

		private static bool HasOnlyFiles(DropRequest request) => request.Payload is { Session: null, Files.Count: > 0 };
	}

	// A step stays in its phase, so the policy refuses a drop beside a step of another phase and leaves the rest to the list policy.
	private sealed class StepDropPolicy(ListDropPolicy lists) : IDropPolicy
	{
		public DropDecision Decide(DropRequest request)
		{
			if (
				request.Payload.TryGetItems(out IReadOnlyList<SampleStep> dragged)
				&& request.TryGetTargetItem(out SampleStep? target)
				&& dragged.Any(step => step.Phase != target.Phase)
			)
			{
				return DropDecision.Reject($"A step stays in its phase, {target.Phase}.");
			}

			return lists.Decide(request);
		}

		public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken) =>
			lists.DropAsync(request, decision, cancellationToken);
	}
}

/// <summary>A step of the build order, which belongs to a phase.</summary>
/// <param name="Phase">The phase the step runs in.</param>
/// <param name="Name">The name of the step.</param>
internal sealed record SampleStep(string Phase, string Name)
{
	/// <summary>The phase and the name of the step, which a list shows and a drag preview carries.</summary>
	public override string ToString() => $"{Phase}: {Name}";
}

/// <summary>A group of the tree, which holds models and other groups.</summary>
/// <param name="name">The name of the group.</param>
/// <remarks>The members are public because a WPF binding reads a public property only.</remarks>
internal sealed class SampleGroup(string name)
{
	/// <summary>The name of the group.</summary>
	public string Name { get; } = name;

	/// <summary>The models and groups the group holds.</summary>
	public ObservableCollection<object> Children { get; } = [];

	/// <summary>The name of the group, which a drag preview carries.</summary>
	public override string ToString() => Name;
}

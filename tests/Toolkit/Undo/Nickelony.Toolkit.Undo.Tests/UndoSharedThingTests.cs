namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// A texture that authors add and remove and that rooms use, where each paint names a place of its own below the texture.
/// </summary>
[TestClass]
public sealed class UndoSharedThingTests
{
	private readonly HashSet<string> _textures = [];
	private readonly Dictionary<int, string?> _rooms = new() { [2] = null, [3] = null, [4] = null };

	private readonly UndoTracker _tracker = new();
	private readonly UndoHistory _level;

	public UndoSharedThingTests() => _level = _tracker.CreateHistory("level");

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task TheUndoOfATexture_IsRefusedWhileARoomUsesIt_AndNamesThePaint()
	{
		AddTexture("ada");
		Paint(3, "bob");

		UndoResult refused = await _level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("Paint room 3", refused.BlockingStep?.Description);
		Assert.Contains("grass", _textures);

		Assert.AreEqual(UndoOutcome.Applied, (await _level.ForAuthor("bob").UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.IsEmpty(_textures);
	}

	[TestMethod]
	public async Task APaint_GoesPastThePaintsOfOthersWithTheSameTexture_InBothDirections()
	{
		AddTexture("ada");
		Paint(2, "ada");
		Paint(3, "bob");

		Assert.AreEqual(UndoOutcome.Applied, (await _level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _level.ForAuthor("bob").UndoAsync(TestContext.CancellationToken)).Outcome);

		Paint(4, "ada");
		Assert.AreEqual(UndoOutcome.Applied, (await _level.ForAuthor("bob").RedoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("grass", _rooms[3]);
	}

	[TestMethod]
	public async Task ARemovedTexture_KeepsAPaintThatWouldPutItBackFromItsUndo()
	{
		AddTexture("ada");
		Paint(3, "bob");
		Paint(3, "bob", texture: null);
		RemoveTexture("ada");

		UndoResult refused = await _level.ForAuthor("bob").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("Remove texture 'grass'", refused.BlockingStep?.Description);
		Assert.IsNull(_rooms[3]);
	}

	// All checks of a step run before its first entry, so the paint of the batch itself still uses the texture then.
	[TestMethod]
	public async Task ATextureWhoseEntryIsBlockedWhileItIsUsed_KeepsABatchThatPaintsWithItFromItsUndo()
	{
		using (_tracker.BeginGroup("batch", "ada"))
		{
			AddTexture("ada", () => _rooms.ContainsValue("grass") ? UndoReadiness.Blocked("A room uses the texture.") : UndoReadiness.Ready);
			Paint(3, "ada");
		}

		UndoResult refused = await _level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.IsNull(refused.BlockingStep);
	}

	private void AddTexture(string author, Func<UndoReadiness>? check = null)
	{
		_ = _textures.Add("grass");

		_level.Record(
			new RecordingUndoEntry("Add texture 'grass'")
			{
				Author = author,
				Places = UndoPlaces.Of("textures/grass"),
				OnUndo = () => _textures.Remove("grass"),
				UndoCheck = check is null ? null : () => Task.FromResult(check()),
			}
		);
	}

	private void RemoveTexture(string author)
	{
		_ = _textures.Remove("grass");

		_level.Record(
			UndoEntryFactory.Create(
				"Remove texture 'grass'",
				undo: () => _textures.Add("grass"),
				redo: () => _textures.Remove("grass"),
				author: author,
				places: UndoPlaces.Of("textures/grass")
			)
		);
	}

	private void Paint(int room, string author, string? texture = "grass")
	{
		string? before = _rooms[room];
		_rooms[room] = texture;

		IEnumerable<string> used = new[] { before, texture }.OfType<string>().Select(name => $"textures/{name}/used-by/room{room}");

		_level.Record(
			UndoEntryFactory.Create(
				$"Paint room {room}",
				undo: () => _rooms[room] = before,
				redo: () => _rooms[room] = texture,
				author: author,
				places: UndoPlaces.Of([$"rooms/{room}/geometry", .. used])
			)
		);
	}
}

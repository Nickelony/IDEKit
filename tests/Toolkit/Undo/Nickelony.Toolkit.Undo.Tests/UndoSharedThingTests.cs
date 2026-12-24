namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// A texture that one author adds and that rooms use, where each paint names the texture as a place of its own.
/// </summary>
[TestClass]
public sealed class UndoSharedThingTests
{
	private readonly HashSet<string> _textures = [];
	private readonly Dictionary<int, string?> _rooms = new() { [2] = null, [3] = null };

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
	public async Task APaint_WaitsForALaterPaintOfAnotherRoomWithTheSameTexture()
	{
		AddTexture("ada");
		Paint(2, "ada");
		Paint(3, "bob");

		UndoResult refused = await _level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("Paint room 3", refused.BlockingStep?.Description);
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

	private void Paint(int room, string author)
	{
		string? before = _rooms[room];
		_rooms[room] = "grass";

		_level.Record(
			UndoEntryFactory.Create(
				$"Paint room {room}",
				undo: () => _rooms[room] = before,
				redo: () => _rooms[room] = "grass",
				author: author,
				places: UndoPlaces.Of($"rooms/{room}/geometry", "textures/grass")
			)
		);
	}
}

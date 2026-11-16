using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// The sample commands of the suite: a room command that falls back to a selection, and the argument shapes
/// the schema covers.
/// </summary>
internal static class TestCommands
{
	public sealed record RotateRoomsArguments(
		[property: System.ComponentModel.Description("Quarter turns. A negative value turns clockwise.")] int QuarterTurns,
		[property: System.ComponentModel.Description("Room ids. Omit to use the selected rooms.")] IReadOnlyList<int>? Rooms = null
	);

	public sealed record RoomList(IReadOnlyList<int> Rooms);

	public enum Direction
	{
		Nearest,
		Farthest,
	}

	public sealed record Point(int X, int Y);

	[System.ComponentModel.Description("Every kind of member the schema covers.")]
	public sealed record EveryShapeArguments(
		string Name,
		Direction Direction,
		Point Origin,
		int Count,
		double Ratio,
		bool Visible,
		IReadOnlyList<string> Tags,
		IReadOnlyDictionary<string, int> Weights,
		string? Note = null,
		Direction Fallback = Direction.Farthest,
		Point? Target = null,
		int? Limit = null
	);

	public sealed class ClassArguments
	{
		[System.ComponentModel.Description("The title.")]
		public required string Title { get; init; }

		public string? Subtitle { get; init; }

		public int Size { get; init; } = 3;
	}

	public sealed record AllOptionalArguments(int Margin = 5, string? Label = null);

	public sealed record NullableWithoutDefaultArguments(int Count, IReadOnlyList<int>? Rooms);

	public sealed class UpperCaseConverter : JsonConverter<string>
	{
		public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetString();

		public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
			writer.WriteStringValue(value.ToUpperInvariant());
	}

	public sealed record ConverterArguments(
		[property: JsonConverter(typeof(UpperCaseConverter)), System.ComponentModel.Description("The name.")] string Name,
		int Count
	);

	/// <summary>
	/// Creates <c>rooms.rotate</c>, which turns the rooms of the arguments or, when they are omitted,
	/// the selected rooms.
	/// </summary>
	/// <param name="selection">The rooms that are selected now.</param>
	/// <param name="kind">The kind of the command.</param>
	public static CommandDescriptor Rotate(Func<IReadOnlyList<int>> selection, CommandKind kind = CommandKind.Action)
	{
		return CommandDescriptor.Create<RotateRoomsArguments, RoomList>(
			"rooms.rotate",
			kind,

			(arguments, _, _) =>
			{
				IReadOnlyList<int> rooms = arguments.Rooms ?? selection();

				if (rooms.Count == 0)
					throw new CommandUnavailableException("No rooms are selected. Pass 'rooms' or select a room.");

				return Task.FromResult(new RoomList(rooms));
			}
		);
	}

	/// <summary>Creates a command with arguments whose handler is given.</summary>
	public static CommandDescriptor WithHandler(
		string id,
		Func<RotateRoomsArguments, CommandContext, CancellationToken, Task<RoomList>> handler,
		CommandKind kind = CommandKind.Action
	)
	{
		return CommandDescriptor.Create(id, kind, handler);
	}

	/// <summary>Creates a command with no arguments whose handler is given.</summary>
	public static CommandDescriptor Parameterless(
		string id,
		Func<CommandContext, CancellationToken, Task<int>> handler,
		CommandKind kind = CommandKind.Action
	)
	{
		return CommandDescriptor.Create(id, kind, handler);
	}

	public static CommandRunRequest Request(string id, string? json = null)
	{
		if (json is null)
			return new CommandRunRequest(id);

		using var document = JsonDocument.Parse(json);

		return new CommandRunRequest(id, document.RootElement);
	}
}

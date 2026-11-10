using System.IO;
using System.Text.Json;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Samples;

/// <summary>Keeps the key-binding overrides of the sample in a JSON file next to the documents.</summary>
/// <remarks>
/// A file that cannot be read as a key-binding document is rejected: the store reports no overrides, refuses every save, and leaves the file
/// as the user wrote it, so a hand edit survives until the user fixes or removes it. A save goes through <see cref="AtomicFileWriter"/>, so a crash
/// during it leaves the previous file whole and never a truncated one.
/// </remarks>
internal sealed class JsonKeyBindingOverrideStore : IKeyBindingOverrideStore
{
	private static readonly JsonSerializerOptions s_writeOptions = new() { WriteIndented = true };

	private static readonly AtomicFileWriter s_writer = new();

	private readonly string _path;

	/// <param name="path">The local path of the overrides file. A missing file means no overrides.</param>
	internal JsonKeyBindingOverrideStore(string path) => _path = path;

	/// <summary>Why the file was rejected, or <see langword="null"/> while the store uses it.</summary>
	internal string? RejectionReason { get; private set; }

	/// <summary>Rejects the file after the key-binding service refused its overrides, so the file stays as it is.</summary>
	/// <param name="reason">Why the service refused the overrides.</param>
	internal void Reject(string reason) => RejectionReason = reason;

	// The sample reads the small file in one step, so the load is complete when it returns; a store with a slow medium awaits here instead.
	public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Load());

	public async Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		if (RejectionReason is not null)
			return false;

		byte[] content = JsonSerializer.SerializeToUtf8Bytes(snapshot, s_writeOptions);

		AtomicWriteResult result = await s_writer.WriteAsync(_path, content, cancellationToken: cancellationToken);

		return result.Outcome is AtomicWriteOutcome.Written;
	}

	private KeyBindingOverrides Load()
	{
		if (RejectionReason is not null || !File.Exists(_path))
			return new KeyBindingOverrides();

		try
		{
			if (JsonSerializer.Deserialize<KeyBindingOverrides>(File.ReadAllText(_path)) is { } overrides)
				return overrides;

			RejectionReason = "The file does not hold a key-binding document.";
		}
		catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
		{
			RejectionReason = exception.Message;
		}

		return new KeyBindingOverrides();
	}
}

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>What a run will leave of a document.</summary>
/// <param name="Text">The text, or <see langword="null"/> when the run deletes the file.</param>
internal sealed record DocumentForecast(string? Text);

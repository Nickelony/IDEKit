using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the server's support for workspace folders.</summary>
/// <param name="Supported">Whether the server handles several workspace folders.</param>
/// <param name="ChangeNotifications">
/// Whether the server wants the <c>workspace/didChangeWorkspaceFolders</c> notification, which it states as <see langword="true"/> or as the string
/// identifier that it registers the notification under.
/// </param>
[JsonConverter(typeof(WorkspaceFoldersCapabilityJsonConverter))]
public readonly record struct WorkspaceFoldersCapability(bool Supported, bool ChangeNotifications);

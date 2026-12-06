using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.Editor.Notifications;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Provides the bookmarked document lines for a bookmark margin.</summary>
/// <remarks>
/// The interface adds no member to <see cref="ILineStatusSource"/>;
/// its name keeps a bookmark margin from taking the lines of another line-status source, such as the unsaved changes.
/// A source that also raises <see cref="IChangeNotificationSource.Changed"/> is watched by a connected margin,
/// which invalidates itself when the notification arrives.
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </remarks>
public interface IBookmarkSource : ILineStatusSource { }

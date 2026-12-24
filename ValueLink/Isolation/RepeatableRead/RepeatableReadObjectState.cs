// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// The state of a record with <see cref="IsolationLevel.RepeatableRead"/>.
/// </summary>
public enum RepeatableReadObjectState
{
    /// <summary>
    /// The current version of the record. This is also the state of a new record without an owner.
    /// </summary>
    Valid,

    /// <summary>
    /// An old version: a writer has replaced or deleted the record. It can still be read, but no longer be edited.
    /// </summary>
    Obsolete,

    /// <summary>
    /// A record that <c>TryLock</c> created, and that its writer has not committed yet. It is removed again if the writer does not commit.
    /// </summary>
    Created,
}

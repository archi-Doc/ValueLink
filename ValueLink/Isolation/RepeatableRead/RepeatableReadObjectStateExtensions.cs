// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// Contains extension methods for <see cref="RepeatableReadObjectState"/>.
/// </summary>
public static class RepeatableReadObjectStateExtensions
{
    /// <summary>
    /// Determines whether the record is the current, committed version.
    /// </summary>
    /// <param name="state">The state of the record.</param>
    /// <returns><see langword="true"/> for <see cref="RepeatableReadObjectState.Valid"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsValid(this RepeatableReadObjectState state)
        => state == RepeatableReadObjectState.Valid;

    /// <summary>
    /// Determines whether the record is an old version, or is not committed yet.
    /// </summary>
    /// <param name="state">The state of the record.</param>
    /// <returns><see langword="false"/> for <see cref="RepeatableReadObjectState.Valid"/>; otherwise, <see langword="true"/>.</returns>
    public static bool IsInvalid(this RepeatableReadObjectState state)
        => state != RepeatableReadObjectState.Valid;
}

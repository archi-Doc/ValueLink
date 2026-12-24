// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;

namespace ValueLink;

/// <summary>
/// Contains flags that control how a data adapter handles its data. Set them with <see cref="DataScope{TData}.SetControlState(DataControlState)"/> while the data is locked.
/// </summary>
/// <remarks>
/// The adapter (<see cref="IDataUnlocker"/>) defines the effect. An adapter can ignore the flags.
/// </remarks>
[Flags]
public enum DataControlState : byte
{
    /// <summary>
    /// No flags are set.
    /// </summary>
    None = 0,

    /// <summary>
    /// The data stays in memory: the adapter does not write it to storage, and does not release it.
    /// </summary>
    Pinned = 1,

    /// <summary>
    /// The data cannot be locked, except with <see cref="AcquisitionMode.GetOnlyIgnoreState"/>. Other attempts result in <see cref="DataScopeResult.NotLockable"/>. Used, for example, before the parent of the data is deleted.
    /// </summary>
    NotLockable = 2,
}

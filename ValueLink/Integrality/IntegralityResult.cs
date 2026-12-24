// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

#pragma warning disable SA1602 // Enumeration items should be documented

namespace ValueLink.Integrality;

/// <summary>
/// The result of a synchronization with <see cref="Integrality{TGoshujin, TObject}"/>.
/// </summary>
public enum IntegralityResult : byte
{
    /// <summary>
    /// Both owners have the same hash, or the single object was added.
    /// </summary>
    Success,

    /// <summary>
    /// Differences remain. For example, there were too many or too large objects for one run, an object was rejected, or an owner changed during the run. You can run the synchronization again.
    /// </summary>
    Incomplete,

    /// <summary>
    /// A request or response is not valid, or <see cref="Integrality{TGoshujin, TObject}.Validate"/> rejected the single object.
    /// </summary>
    InvalidData,

    /// <summary>
    /// The owner already contains <see cref="Integrality{TGoshujin, TObject}.MaxItems"/> objects. Only the result of <see cref="Integrality{TGoshujin, TObject}.IntegrateObject"/>.
    /// </summary>
    LimitExceeded,
}

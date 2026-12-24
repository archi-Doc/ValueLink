// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink.Integrality;

/// <summary>
/// Provides the settings of <see cref="Integrality{TGoshujin, TObject}"/> to generated code.
/// </summary>
public interface IIntegralityEngine
{
    /// <summary>
    /// Gets the maximum number of objects that the source reports, and that the local owner accepts.
    /// </summary>
    int MaxItems { get; }

    /// <summary>
    /// Gets a value indicating whether local objects are removed if the source did not report their keys.
    /// </summary>
    bool RemoveIfItemNotFound { get; }

    /// <summary>
    /// Gets the maximum size of a response with objects, in bytes.
    /// </summary>
    int MaxResponseLength { get; }

    /// <summary>
    /// Gets the maximum number of object requests in one run.
    /// </summary>
    int MaxIterationCount { get; }

    /// <summary>
    /// Decides whether a received object is added to the local owner.
    /// </summary>
    /// <param name="goshujin">The local owner.</param>
    /// <param name="newItem">The received object.</param>
    /// <param name="oldItem">The local object with the same unique key, or <see langword="null"/> if there is none.</param>
    /// <returns><see langword="true"/> to add the received object, which replaces the local one; <see langword="false"/> to ignore it.</returns>
    bool Validate(object goshujin, object newItem, object? oldItem);
}

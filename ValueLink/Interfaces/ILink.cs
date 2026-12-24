// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// The position of an object in a chain. The <c>Link</c> structs of all chains implement it.
/// </summary>
/// <typeparam name="T">The type of the objects.</typeparam>
public interface ILink<T>
{
    /// <summary>
    /// Gets a value indicating whether the object is in the chain.
    /// </summary>
    bool IsLinked { get; }
}

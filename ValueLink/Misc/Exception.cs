// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// Reports that a writer was requested while the lock of the owner is held. Reserved: the library does not throw this exception.
/// </summary>
public class LockOrderException : System.Exception
{
    private const string ExceptionMessage = "To prevent deadlock, it is not possible to acquire a Writer lock from within a Goshujin lock.";

    /// <summary>
    /// Initializes a new instance of the <see cref="LockOrderException"/> class.
    /// </summary>
    public LockOrderException()
        : base(ExceptionMessage)
    {
    }
}

/// <summary>
/// Thrown when an object is passed to a chain of an owner to which it does not belong.
/// </summary>
/// <remarks>
/// The object has another owner or none. Add it to the owner of the chain first: <c>owner.Add(obj)</c>.
/// </remarks>
public class UnmatchedGoshujinException : System.Exception
{
    private const string ExceptionMessage = "This object is the property of different Goshujin-sama.";

    /// <summary>
    /// Initializes a new instance of the <see cref="UnmatchedGoshujinException"/> class.
    /// </summary>
    public UnmatchedGoshujinException()
        : base(ExceptionMessage)
    {
    }
}

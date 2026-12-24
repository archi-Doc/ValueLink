// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using Arc.Collections;

namespace ValueLink.Integrality;

/// <summary>
/// Creates and reads responses that contain only a result. Useful to answer a request without an owner.
/// </summary>
public static class IntegralityResultHelper
{
    static IntegralityResultHelper()
    {
        byte[] bytes;

        bytes = [(byte)IntegralityResult.Incomplete,];
        // The memory overload wraps ordinary storage without a shared reference counter.
        IncompleteMemory = BytePool.RentedMemory.CreateFrom(bytes.AsMemory());

        bytes = [(byte)IntegralityResult.InvalidData,];
        InvalidDataMemory = BytePool.RentedMemory.CreateFrom(bytes.AsMemory());

        // bytes = new byte[] { (byte)IntegralityResult.NotImplemented, };
        // NotImplemented = BytePool.RentArray.CreateFrom(bytes).AsMemory();
    }

    /// <summary>
    /// Determines whether a response contains data or only a result.
    /// </summary>
    /// <param name="rentedMemory">The response.</param>
    /// <param name="result"><see cref="IntegralityResult.Success"/> if the response contains data, <see cref="IntegralityResult.InvalidData"/> if it is empty, or the result that its single byte contains.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ParseResult(BytePool.RentedMemory rentedMemory, out IntegralityResult result)
    {
        if (rentedMemory.Length == 0)
        {
            result = IntegralityResult.InvalidData;
        }
        else if (rentedMemory.Length == 1)
        {
            result = (IntegralityResult)rentedMemory.Span[0];
        }
        else
        {
            result = IntegralityResult.Success;
        }
    }

    /// <summary>
    /// A response that ends the run with <see cref="IntegralityResult.Incomplete"/>.
    /// </summary>
    public static readonly BytePool.RentedMemory IncompleteMemory;

    /// <summary>
    /// A response that ends the run with <see cref="IntegralityResult.InvalidData"/>. Return it, for example, if the source owner does not exist.
    /// </summary>
    public static readonly BytePool.RentedMemory InvalidDataMemory;

    // public static readonly BytePool.RentedMemory NotImplemented;
}

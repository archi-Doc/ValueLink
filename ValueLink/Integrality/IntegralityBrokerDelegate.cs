// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

#pragma warning disable SA1602 // Enumeration items should be documented

using System;
using System.Threading;
using System.Threading.Tasks;
using Arc.Collections;

namespace ValueLink.Integrality;

/// <summary>
/// Sends a request to the source owner, and returns its response.
/// </summary>
/// <param name="request">The request. Its memory is valid only until the returned task completes.</param>
/// <param name="cancellationToken">The token that was passed to <see cref="Integrality{TGoshujin, TObject}.Integrate"/>.</param>
/// <returns>The response that <see cref="Integrality{TGoshujin, TObject}.Differentiate"/> created on the source side. The caller returns its memory to the pool, so do not use it afterwards. An empty response means <see cref="IntegralityResult.InvalidData"/>.</returns>
public delegate Task<BytePool.RentedMemory> IntegralityBrokerDelegate(ReadOnlyMemory<byte> request, CancellationToken cancellationToken);

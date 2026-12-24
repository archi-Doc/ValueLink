// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink.Integrality;

/// <summary>
/// The first byte of a synchronization packet. For generated code; applications transfer packets without reading them.
/// </summary>
public enum IntegralityPacketType : byte
{
    /// <summary>
    /// A request with the hash of the local owner.
    /// </summary>
    Probe,

    /// <summary>
    /// A response with the hash of the source owner, and with the key and hash of each object if the hashes differ.
    /// </summary>
    ProbeResponse,

    /// <summary>
    /// A request with the keys of the objects to transfer.
    /// </summary>
    Get,

    /// <summary>
    /// A response with the requested objects.
    /// </summary>
    GetResponse,
}

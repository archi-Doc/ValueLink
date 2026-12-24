// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink.Integrality;

/// <summary>
/// Contains the default values of <see cref="Integrality{TGoshujin, TObject}"/>.
/// </summary>
public static class IntegralityConstants
{
    /// <summary>
    /// The default of <see cref="Integrality{TGoshujin, TObject}.MaxResponseLength"/>: 4 MiB - 1 KiB.
    /// </summary>
    public const int DefaultMaxResponseLength = (1024 * 1024 * 4) - 1024; // ConnectionAgreement.MaxBlockSize

    /// <summary>
    /// The default of <see cref="Integrality{TGoshujin, TObject}.MaxIterationCount"/>: 3.
    /// </summary>
    public const int DefaultMaxIterationCount = 3;
}

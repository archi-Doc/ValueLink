// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

#pragma warning disable SA1602 // Enumeration items should be documented

namespace ValueLink.Integrality;

/// <summary>
/// The result of <see cref="Integrality{TGoshujin, TObject}.Integrate"/>, with the number of changes.
/// </summary>
public readonly record struct IntegralityResultAndCount
{
    /// <summary>
    /// The result of the run.
    /// </summary>
    public readonly IntegralityResult Result;

    /// <summary>
    /// The number of object requests. 0 if the first comparison was sufficient.
    /// </summary>
    public readonly int IterationCount;

    /// <summary>
    /// The number of objects that were added or replaced.
    /// </summary>
    public readonly int IntegratedCount;

    /// <summary>
    /// The number that <see cref="Integrality{TGoshujin, TObject}.Trim"/> returned.
    /// </summary>
    public readonly int TrimmedCount;

    /// <summary>
    /// Gets a value indicating whether <see cref="Result"/> is <see cref="IntegralityResult.Success"/>.
    /// </summary>
    public bool IsSuccess => this.Result == IntegralityResult.Success;

    /// <summary>
    /// Gets a value indicating whether objects were added, replaced, or trimmed.
    /// </summary>
    /// <remarks>
    /// It does not include objects that were removed because of <see cref="Integrality{TGoshujin, TObject}.RemoveIfItemNotFound"/>.
    /// </remarks>
    public bool IsModified => this.IntegratedCount > 0 || this.TrimmedCount > 0;

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegralityResultAndCount"/> struct without changes.
    /// </summary>
    /// <param name="result">The result of the run.</param>
    public IntegralityResultAndCount(IntegralityResult result)
    {
        this.Result = result;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegralityResultAndCount"/> struct.
    /// </summary>
    /// <param name="result">The result of the run.</param>
    /// <param name="iterationCount">The number of object requests.</param>
    /// <param name="integratedCount">The number of objects that were added or replaced.</param>
    /// <param name="trimmedCount">The number of objects that were trimmed.</param>
    public IntegralityResultAndCount(IntegralityResult result, int iterationCount, int integratedCount, int trimmedCount)
    {
        this.Result = result;
        this.IterationCount = iterationCount;
        this.IntegratedCount = integratedCount;
        this.TrimmedCount = trimmedCount;
    }
}

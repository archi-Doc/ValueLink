// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Tinyhand;

namespace ValueLink;

/// <summary>
/// The result of an attempt to lock data. If the attempt succeeded, the scope contains the data, and keeps it locked until the scope is disposed.
/// </summary>
/// <typeparam name="TData">The type of the data.</typeparam>
/// <remarks>
/// Always dispose the scope, and check <see cref="IsValid"/> before you use <see cref="Data"/>. If it is <see langword="false"/>, <see cref="Result"/> contains the reason.<br/>
/// This is a mutable struct: do not copy it, because each copy would release the lock again.
/// </remarks>
/// <example>
/// <code>
/// using (var scope = await owner.TryLock(key, AcquisitionMode.GetOrCreate))
/// {
///     if (scope.IsValid)
///     {
///         scope.Data.Text = "Hello";
///     }
/// }
/// </code>
/// </example>
public record struct DataScope<TData> : IDisposable
    where TData : notnull
{
    /// <summary>
    /// The result of the attempt. It does not change when the scope is disposed.
    /// </summary>
    public readonly DataScopeResult Result;
    // public readonly bool NewlyCreated; // We considered adding NewlyCreated, but since TryLock does not always succeed, the determination and initialization of NewlyCreated will be handled on the object side rather than in DataScope.
    private TData? data;
    private IDataUnlocker? dataUnlocker;
    private IStructuralObject? structuralObject;

    /// <summary>
    /// Gets the locked data, or the default value if the scope is not valid.
    /// </summary>
    public readonly TData? Data => this.data;

    /// <summary>
    /// Gets a value indicating whether the scope contains locked data. It becomes <see langword="false"/> when the scope is disposed.
    /// </summary>
    [MemberNotNullWhen(true, nameof(Data))]
    public readonly bool IsValid => this.dataUnlocker is not null && this.data is not null;

    /// <summary>
    /// Gets a value indicating whether the scope is valid and contains existing data.
    /// </summary>
    [MemberNotNullWhen(true, nameof(Data))]
    public readonly bool IsRetrieved => this.Result == DataScopeResult.Retrieved && this.IsValid;

    /// <summary>
    /// Gets a value indicating whether the scope is valid and contains new data.
    /// </summary>
    [MemberNotNullWhen(true, nameof(Data))]
    public readonly bool IsCreated => this.Result == DataScopeResult.Created && this.IsValid;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataScope{TData}"/> struct with locked data. For implementations of <see cref="IDataLocker{TData}"/>.
    /// </summary>
    /// <param name="result"><see cref="DataScopeResult.Retrieved"/> or <see cref="DataScopeResult.Created"/>.</param>
    /// <param name="data">The locked data.</param>
    /// <param name="dataUnlocker">Releases the lock when the scope is disposed.</param>
    /// <param name="structuralObject">The object that <see cref="UnlockAndDelete(DateTime)"/> deletes, usually the object that contains the data.</param>
    public DataScope(DataScopeResult result, TData data, IDataUnlocker dataUnlocker, IStructuralObject structuralObject)
    {
        this.Result = result;
        this.data = data;
        this.dataUnlocker = dataUnlocker;
        this.structuralObject = structuralObject;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DataScope{TData}"/> struct without data. For implementations of <see cref="IDataLocker{TData}"/> that could not lock the data.
    /// </summary>
    /// <param name="result">The reason, such as <see cref="DataScopeResult.Timeout"/>.</param>
    public DataScope(DataScopeResult result)
    {
        this.Result = result;
    }

    /// <summary>
    /// Returns the control flags of the locked data.
    /// </summary>
    /// <returns>The flags, or <see cref="DataControlState.None"/> if the scope is not valid.</returns>
    public readonly DataControlState GetControlState()
    {
        if (this.dataUnlocker is { } dataUnlocker)
        {
            return dataUnlocker.GetControlState();
        }

        return default;
    }

    /// <summary>
    /// Sets the control flags of the locked data. Does nothing if the scope is not valid.
    /// </summary>
    /// <param name="state">The new flags, which replace the old ones.</param>
    public readonly void SetControlState(DataControlState state)
    {
        this.dataUnlocker?.SetControlState(state);
    }

    /// <summary>
    /// Releases the lock, and deletes the object that contains the data. The scope is no longer valid.
    /// </summary>
    /// <remarks>
    /// Does nothing if the scope is not valid.
    /// </remarks>
    /// <param name="forceDeleteAfter">The UTC time after which the object is deleted even if something else locks it. The default value waits without a limit.</param>
    /// <returns>A task that completes when the object is deleted.</returns>
    public Task UnlockAndDelete(DateTime forceDeleteAfter = default)
    {
        var dataUnlocker = this.dataUnlocker;
        var structuralObject = this.structuralObject;
        this.data = default;
        this.dataUnlocker = default;
        this.structuralObject = default;
        if (dataUnlocker?.UnlockAndDelete() == true && structuralObject is not null)
        {// Deleted
            return structuralObject.DeleteData(forceDeleteAfter, true);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Releases the lock. The scope is no longer valid. Further calls do nothing.
    /// </summary>
    public void Dispose()
    {
        var dataUnlocker = this.dataUnlocker;
        this.data = default;
        this.dataUnlocker = default;
        this.structuralObject = default;
        dataUnlocker?.Unlock();
    }
}

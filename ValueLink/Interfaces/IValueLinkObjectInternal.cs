// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace ValueLink;

/// <summary>
/// Calls the generated methods of <see cref="IValueLinkObjectInternal{TGoshujin, TObject}"/>. For generated code: use <c>owner.Add</c>, <c>owner.Remove</c>, and <c>obj.Goshujin</c> instead.
/// </summary>
/// <typeparam name="TGoshujin">The type of the generated owner.</typeparam>
/// <typeparam name="TObject">The type of the objects.</typeparam>
public static class ValueLinkInternalHelper<TGoshujin, TObject>
    where TGoshujin : class, IGoshujin
    where TObject : class, IValueLinkObjectInternal<TGoshujin, TObject>
{
    /// <summary>
    /// Sets the owner of an object, and adds the object to the chains of the owner. The object must not have another owner.
    /// </summary>
    /// <param name="obj">The object to add.</param>
    /// <param name="goshujin">The new owner.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the change in the journal.</param>
    public static void AddToGoshujin(TObject obj, TGoshujin? goshujin, bool writeJournal = true)
        => TObject.AddToGoshujin(obj, goshujin, writeJournal);

    /// <summary>
    /// Removes an object from its owner and from all chains.
    /// </summary>
    /// <param name="obj">The object to remove.</param>
    /// <param name="goshujin">The owner that the object must have, or <see langword="null"/> to accept any owner.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the change in the journal.</param>
    /// <returns><see langword="false"/> if the object has another owner than <paramref name="goshujin"/>, or no owner although one is specified; otherwise, <see langword="true"/>.</returns>
    public static bool RemoveFromGoshujin(TObject obj, TGoshujin? goshujin, bool writeJournal = true)
        => TObject.RemoveFromGoshujin(obj, goshujin, writeJournal);

    /// <summary>
    /// Moves an object from its current owner to another one.
    /// </summary>
    /// <param name="obj">The object to move.</param>
    /// <param name="goshujin">The new owner, or <see langword="null"/> to remove the object from its owner.</param>
    public static void SetGoshujin(TObject obj, TGoshujin? goshujin)
        => TObject.SetGoshujin(obj, goshujin);
}

/// <summary>
/// Contains the operations of a model that change its owner. The generator implements it for every model; do not implement it yourself.
/// </summary>
/// <typeparam name="TGoshujin">The type of the generated owner.</typeparam>
/// <typeparam name="TObject">The type of the objects.</typeparam>
public interface IValueLinkObjectInternal<TGoshujin, TObject>
    where TGoshujin : class, IGoshujin
    where TObject : class
{
    /// <summary>
    /// Sets the owner of an object, and adds the object to the chains of the owner. The object must not have another owner.
    /// </summary>
    /// <param name="obj">The object to add.</param>
    /// <param name="goshujin">The new owner.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the change in the journal.</param>
    static abstract void AddToGoshujin(TObject obj, TGoshujin? goshujin, bool writeJournal);

    /// <summary>
    /// Removes an object from its owner and from all chains.
    /// </summary>
    /// <param name="obj">The object to remove.</param>
    /// <param name="goshujin">The owner that the object must have, or <see langword="null"/> to accept any owner.</param>
    /// <param name="writeJournal"><see langword="true"/> to record the change in the journal.</param>
    /// <returns><see langword="false"/> if the object has another owner than <paramref name="goshujin"/>, or no owner although one is specified; otherwise, <see langword="true"/>.</returns>
    static abstract bool RemoveFromGoshujin(TObject obj, TGoshujin? goshujin, bool writeJournal);

    /// <summary>
    /// Moves an object from its current owner to another one.
    /// </summary>
    /// <param name="obj">The object to move.</param>
    /// <param name="goshujin">The new owner, or <see langword="null"/> to remove the object from its owner.</param>
    static abstract void SetGoshujin(TObject obj, TGoshujin? goshujin);
}

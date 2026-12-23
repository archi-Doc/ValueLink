// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using ValueLink;
using Xunit;

namespace xUnitTest.Coverage;

/// <summary>
/// Provides a repeatable-read fixture linked to every chain type.
/// </summary>
[ValueLinkObject(Isolation = IsolationLevel.RepeatableRead)]
public partial record MultiChainRecord
{
    [Link(Type = ChainType.Ordered, Primary = true, Unique = true)]
    [Link(Type = ChainType.ReverseOrdered, Name = "Reverse")]
    [Link(Type = ChainType.Unordered, Name = "Hash")]
    public int Id { get; private set; }

    public string Text { get; private set; } = string.Empty;

    [Link(Type = ChainType.List, Name = "List")]
    [Link(Type = ChainType.LinkedList, Name = "Linked")]
    [Link(Type = ChainType.QueueList, Name = "Queue")]
    [Link(Type = ChainType.StackList, Name = "Stack")]
    [Link(Type = ChainType.SlidingList, Name = "Sliding")]
    [Link(Type = ChainType.Observable, Name = "Observable")]
    public MultiChainRecord()
    {
    }
}

/// <summary>
/// Tests that every chain type follows published, moved, and deleted record copies.
/// </summary>
public class CopyOnWriteChainTest
{
    [Fact]
    public void CommitReplacesTheRecordInPlaceInEveryChain()
    {
        var owner = CreateOwner(1, 2, 3);
        var original = owner.TryGet(2)!;
        var events = new List<NotifyCollectionChangedEventArgs>();
        ((INotifyCollectionChanged)owner.ObservableChain).CollectionChanged += (_, e) => events.Add(e);
        MultiChainRecord updated;
        using (var writer = owner.TryLock(2)!)
        {
            writer.Text = "updated";
            updated = writer.Commit()!;
        }

        Assert.NotSame(original, updated);
        Assert.Same(updated, owner.TryGet(2));
        AssertChains(owner, 1, 2, 3);
        Assert.Equal([1, 2, 3], owner.SlidingChain.Select(x => x.Id));
        Assert.Same(updated, owner.SlidingChain.GetOrDefault(owner.SlidingChain.StartPosition + 1));
        var replaced = Assert.Single(events);
        Assert.Equal(NotifyCollectionChangedAction.Replace, replaced.Action);
        Assert.Equal(1, replaced.NewStartingIndex);
        Assert.Same(updated, replaced.NewItems![0]);
        Assert.Same(original, replaced.OldItems![0]);
        Assert.Equal(1, owner.ObservableChain.IndexOf(updated));
        Assert.Equal(-1, owner.ObservableChain.IndexOf(original));
        Assert.Equal(1, owner.ListChain.IndexOf(updated));
        Assert.Equal(-1, owner.ListChain.IndexOf(original));

        // An instance that is no longer stored must not replace anything.
        owner.ObservableChain.UnsafeReplaceInstance(original, original);
        owner.ListChain.UnsafeReplaceInstance(original, original);
        Assert.Single(events);
        AssertChains(owner, 1, 2, 3);
    }

    [Fact]
    public void KeyChangesDeletionAndMovesReachEveryChain()
    {
        var owner = CreateOwner(1, 2, 3);
        var other = CreateOwner(9);
        using (var writer = owner.TryLock(2)!)
        {
            writer.Id = 5;
            Assert.NotNull(writer.Commit());
        }

        AssertChains(owner, 1, 5, 3);
        using (var writer = owner.TryLock(5)!)
        {
            writer.Goshujin = other;
            Assert.NotNull(writer.Commit());
        }

        AssertChains(owner, 1, 3);
        Assert.Equal([1, 3], owner.SlidingChain.Select(x => x.Id));
        AssertChains(other, 9, 5);
        Assert.Equal([9], other.SlidingChain.Select(x => x.Id)); // Sliding chains are never linked automatically.
        using (var writer = other.TryLock(5)!)
        {
            writer.Text = "moved";
            Assert.NotNull(writer.Commit());
        }

        AssertChains(other, 9, 5);
        Assert.All(Chains(other), x => Assert.Equal("moved", x.Single(y => y.Id == 5).Text));
        using (var writer = owner.TryLock(1)!)
        {
            writer.Delete();
            writer.Commit();
        }

        AssertChains(owner, 3);
        Assert.Equal([3], owner.SlidingChain.Select(x => x.Id));
        Assert.Equal(0, owner.AcquisitionCount);
        Assert.Equal(0, other.AcquisitionCount);
    }

    [Fact]
    public void ReplacementRejectsAnotherOwnersRecord()
    {
        var owner = CreateOwner(1);
        var foreign = CreateOwner(2).TryGet(2)!;
        Assert.Throws<UnmatchedGoshujinException>(() => owner.IdChain.UnsafeReplaceInstance(foreign, foreign));
        Assert.Throws<UnmatchedGoshujinException>(() => owner.HashChain.UnsafeReplaceInstance(foreign, foreign));
        Assert.Throws<UnmatchedGoshujinException>(() => owner.ListChain.UnsafeReplaceInstance(foreign, foreign));
        Assert.Throws<UnmatchedGoshujinException>(() => owner.LinkedChain.UnsafeReplaceInstance(foreign, foreign));
        Assert.Throws<UnmatchedGoshujinException>(() => owner.QueueChain.UnsafeReplaceInstance(foreign, foreign));
        Assert.Throws<UnmatchedGoshujinException>(() => owner.StackChain.UnsafeReplaceInstance(foreign, foreign));
        Assert.Throws<UnmatchedGoshujinException>(() => owner.SlidingChain.UnsafeReplaceInstance(foreign, foreign));
        Assert.Throws<UnmatchedGoshujinException>(() => owner.ObservableChain.UnsafeReplaceInstance(foreign, foreign));
        AssertChains(owner, 1);
    }

    private static MultiChainRecord.GoshujinClass CreateOwner(params int[] ids)
    {
        var owner = new MultiChainRecord.GoshujinClass();
        owner.SlidingChain.Resize(8);
        foreach (var id in ids)
        {
            using var writer = owner.TryLock(id, AcquisitionMode.CreateOnly)!;
            Assert.True(owner.SlidingChain.Add(writer.Commit()!));
        }

        return owner;
    }

    private static IEnumerable<MultiChainRecord>[] Chains(MultiChainRecord.GoshujinClass g)
        => [g.IdChain, g.ReverseChain, g.HashChain, g.ListChain, g.LinkedChain, g.QueueChain, g.StackChain, g.ObservableChain];

    private static void AssertChains(MultiChainRecord.GoshujinClass g, params int[] ids)
    {
        Assert.Equal(ids.Order(), g.IdChain.Select(x => x.Id));
        Assert.Equal(ids.OrderDescending(), g.ReverseChain.Select(x => x.Id));
        Assert.Equal(ids.Order(), g.HashChain.Select(x => x.Id).Order());
        foreach (var chain in Chains(g).Skip(3))
        {// These chains keep the insertion order.
            Assert.Equal(ids, chain.Select(x => x.Id));
        }

        Assert.All(Chains(g), chain => Assert.All(chain, x => Assert.Same(g.TryGet(x.Id), x)));
    }
}

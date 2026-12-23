// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using ValueLink;
using Xunit;

namespace xUnitTest.Coverage;

/// <summary>
/// Tests the notification contract and index operations of observable chains.
/// </summary>
public class ObservableContractTest
{
    [Fact]
    public void NotificationsUseTheChainAsTheirSender()
    {
        var chain = CreateChain(2, out var items);
        var senders = new List<object?>();
        ((INotifyCollectionChanged)chain).CollectionChanged += (sender, _) => senders.Add(sender);
        ((INotifyPropertyChanged)chain).PropertyChanged += (sender, _) => senders.Add(sender);
        chain.Move(0, 1);
        chain.Remove(items[0]);
        chain[0] = items[0];
        chain.Add(items[1]);
        chain.Clear();
        Assert.Equal(13, senders.Count); // 2 notifications for Move and Replace, 3 for the others.
        Assert.All(senders, x => Assert.Same(chain, x));
    }

    [Fact]
    public void ReplaceReportsBothObjectsWithoutChangingTheCount()
    {
        var chain = CreateChain(4, out var items);
        chain.Remove(items[3]);
        var log = new List<string?>();
        NotifyCollectionChangedEventArgs? replaced = null;
        ((INotifyPropertyChanged)chain).PropertyChanged += (_, e) => log.Add(e.PropertyName);
        ((INotifyCollectionChanged)chain).CollectionChanged += (_, e) =>
        {
            log.Add(e.Action.ToString());
            replaced = e;
        };
        chain[1] = items[3];
        Assert.Equal(new[] { "Item[]", "Replace" }, log);
        Assert.NotNull(replaced);
        Assert.Same(items[3], Assert.Single(replaced.NewItems!.Cast<ChainItem>()));
        Assert.Same(items[1], Assert.Single(replaced.OldItems!.Cast<ChainItem>()));
        Assert.Equal(1, replaced.NewStartingIndex);
        Assert.Equal(1, replaced.OldStartingIndex);
        Assert.Equal(new[] { items[0], items[3], items[2] }, chain);
        Assert.False(items[1].ObservableLink.IsLinked);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(6)]
    public void MoveMatchesRemovalFollowedByInsertion(int count)
    {
        for (var from = 0; from < count; from++)
        {
            for (var to = 0; to < count; to++)
            {
                var chain = CreateChain(count, out var items);
                var expected = items.ToList();
                expected.RemoveAt(from);
                expected.Insert(to, items[from]);
                var log = new List<string?>();
                NotifyCollectionChangedEventArgs? moved = null;
                ((INotifyPropertyChanged)chain).PropertyChanged += (_, e) => log.Add(e.PropertyName);
                ((INotifyCollectionChanged)chain).CollectionChanged += (_, e) => moved = e;
                chain.Move(from, to);
                Assert.Equal(expected, chain);
                Assert.Equal(new[] { "Item[]" }, log);
                Assert.NotNull(moved);
                Assert.Equal(NotifyCollectionChangedAction.Move, moved.Action);
                Assert.Same(items[from], moved.NewItems![0]);
                Assert.Equal((from, to), (moved.OldStartingIndex, moved.NewStartingIndex));
                Assert.All(items, x => Assert.True(x.ObservableLink.IsLinked));
            }
        }
    }

    [Theory]
    [InlineData(NotifyCollectionChangedAction.Add)]
    [InlineData(NotifyCollectionChangedAction.Remove)]
    [InlineData(NotifyCollectionChangedAction.Replace)]
    [InlineData(NotifyCollectionChangedAction.Move)]
    [InlineData(NotifyCollectionChangedAction.Reset)]
    public void EveryMutationInvalidatesOutstandingEnumerators(NotifyCollectionChangedAction action)
    {
        var chain = CreateChain(4, out var items);
        chain.Remove(items[3]);
        using var enumerator = chain.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        switch (action)
        {
            case NotifyCollectionChangedAction.Add: chain.Insert(1, items[3]); break;
            case NotifyCollectionChangedAction.Remove: chain.RemoveAt(2); break;
            case NotifyCollectionChangedAction.Replace: chain[2] = items[3]; break;
            case NotifyCollectionChangedAction.Move: chain.Move(0, 2); break;
            default: chain.Clear(); break;
        }

        var moved = enumerator;
        Assert.Throws<InvalidOperationException>(() => moved.MoveNext());
    }

    [Fact]
    public void ASoleSubscriberMayMutateTheChain()
    {
        var chain = CreateChain(3, out var items);
        chain.Clear();
        var actions = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)chain).CollectionChanged += (_, e) =>
        {
            actions.Add(e.Action);
            if (chain.Count < items.Length && e.Action == NotifyCollectionChangedAction.Add)
            {
                chain.Add(items[chain.Count]);
            }
        };
        chain.Add(items[0]);
        Assert.Equal(items, chain);
        Assert.Equal(3, actions.Count);
    }

    [Fact]
    public void AThrowingSubscriberDoesNotBlockLaterMutations()
    {
        var chain = CreateChain(2, out var items);
        var observable = (INotifyCollectionChanged)chain;
        var fail = true;
        observable.CollectionChanged += (_, _) =>
        {
            if (fail)
            {
                throw new InvalidOperationException("Subscriber failed.");
            }
        };
        var notified = 0;
        observable.CollectionChanged += (_, _) => notified++;
        Assert.Throws<InvalidOperationException>(() => chain.Remove(items[0]));
        Assert.Equal(new[] { items[1] }, chain);
        fail = false;
        chain.Add(items[0]); // Rejected if the failed notification still counted as in progress.
        chain.Move(0, 1);
        chain.Clear();
        Assert.Empty(chain);
        Assert.Equal(3, notified);
    }

    [Fact]
    public void ReentrantMutationsAreRejectedBeforeAnythingChanges()
    {
        var chain = CreateChain(4, out var items);
        chain.Remove(items[3]);
        var rejected = 0;
        NotifyCollectionChangedEventHandler handler = (_, _) =>
        {
            var expected = chain.ToArray();
            Assert.Throws<InvalidOperationException>(() => chain.Add(items[0]));
            Assert.Throws<InvalidOperationException>(() => chain.Insert(0, items[3]));
            Assert.Throws<InvalidOperationException>(() => chain[0] = items[3]);
            Assert.Throws<InvalidOperationException>(() => chain.RemoveAt(0));
            Assert.Throws<InvalidOperationException>(() => chain.Move(0, 1));
            Assert.Throws<InvalidOperationException>(() => chain.Clear());
            Assert.Equal(expected, chain);
            Assert.All(expected, x => Assert.True(x.ObservableLink.IsLinked));
            Assert.False(items[3].ObservableLink.IsLinked);
            rejected++;
        };
        ((INotifyCollectionChanged)chain).CollectionChanged += handler;
        ((INotifyCollectionChanged)chain).CollectionChanged += handler;
        chain.Move(2, 0);
        Assert.Equal(2, rejected);
        Assert.Equal(new[] { items[2], items[0], items[1] }, chain);
    }

    [Fact]
    public void AccessAndCopyMatchTheListContract()
    {
        var chain = CreateChain(3, out var items);
        Assert.False(chain.IsReadOnly);
        Assert.Throws<ArgumentOutOfRangeException>(() => chain[3]);
        Assert.Throws<ArgumentOutOfRangeException>(() => chain[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => chain.RemoveAt(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => chain.Move(3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => chain.Move(0, -1));
        Assert.Equal(-1, chain.IndexOf(null!));
        var destination = new ChainItem[3];
        chain.CopyTo(destination);
        Assert.Equal(items, destination);
        var objects = new object[4];
        ((ICollection)chain).CopyTo(objects, 1);
        Assert.Equal(new object?[] { null, items[0], items[1], items[2] }, objects);
        Assert.Throws<ArgumentException>(() => chain.CopyTo(destination, 1));
        Assert.ThrowsAny<ArgumentException>(() => ((ICollection)chain).CopyTo(objects, 2));
        Assert.ThrowsAny<ArgumentException>(() => ((ICollection)chain).CopyTo(new int[3], 0));
        Assert.Equal(items, ((IEnumerable)chain).Cast<ChainItem>());
        Assert.Equal(items, chain);
    }

    private static ObservableChain<ChainItem> CreateChain(int count, out ChainItem[] items)
    {
        var owner = ChainContractTest.NewOwner();
        items = Enumerable.Range(0, count).Select(x => new ChainItem(x) { Goshujin = owner }).ToArray();
        return owner.ObservableChain;
    }
}

// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Linq;
using ValueLink;
using ValueLink.Internal;
using Xunit;

namespace xUnitTest.Coverage;

/// <summary>
/// Tests the helpers shared by generated code and library settings.
/// </summary>
public class RuntimeHelperTest
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(23)]
    public void AutomataKeysPackUpToEightBytesInLittleEndianOrder(int length)
    {
        var bytes = Enumerable.Range(1, length).Select(x => (byte)(x * 11)).ToArray();
        ReadOnlySpan<byte> span = bytes;
        foreach (var chunk in bytes.Chunk(8))
        {
            ulong expected = 0;
            for (var i = chunk.Length - 1; i >= 0; i--)
            {
                expected = (expected << 8) | chunk[i];
            }

            Assert.Equal(expected, AutomataKey.GetKey(ref span));
        }

        Assert.True(span.IsEmpty);
        Assert.ThrowsAny<Exception>(() =>
        {
            var empty = ReadOnlySpan<byte>.Empty;
            AutomataKey.GetKey(ref empty);
        });
    }

    [Fact]
    public void LockTimeoutPropertiesShareOneSetting()
    {
        // The setting is process-wide, so its value must stay unchanged for tests running in parallel.
        var timeout = ValueLinkSettings.LockTimeout;
        Assert.Equal(timeout.TotalMilliseconds, ValueLinkSettings.LockTimeoutInMilliseconds);
        ValueLinkSettings.LockTimeoutInMilliseconds = (int)timeout.TotalMilliseconds;
        Assert.Equal(timeout, ValueLinkSettings.LockTimeout);
        ValueLinkSettings.LockTimeout = timeout;
        Assert.Equal(timeout.TotalMilliseconds, ValueLinkSettings.LockTimeoutInMilliseconds);
    }
}

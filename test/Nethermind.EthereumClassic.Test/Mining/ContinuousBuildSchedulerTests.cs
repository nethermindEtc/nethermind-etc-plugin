// SPDX-FileCopyrightText: 2025 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Nethermind.EthereumClassic.Mining;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Test.Mining;

[TestFixture]
public class ContinuousBuildSchedulerTests
{
    // Waits only guard against a hang: on working code each one ends as soon as the scheduler gets there.
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Drives the scheduler without a clock: its waiter before each retry parks until <see cref="Retry"/>, so a test
    /// decides when the queue is checked again.
    /// </summary>
    private sealed class Harness : IDisposable
    {
        private int _builds;
        private volatile bool _queueEmpty = true;
        private readonly SemaphoreSlim _built = new(0);
        private readonly SemaphoreSlim _parked = new(0);
        private readonly SemaphoreSlim _retry = new(0);
        private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Harness()
        {
            Scheduler = new ContinuousBuildScheduler(
                isQueueEmpty: () => _queueEmpty,
                requestBuild: () =>
                {
                    Interlocked.Increment(ref _builds);
                    _built.Release();
                },
                canProduceChanged: CanProduceChanges.Add,
                waitBeforeRetry: WaitForRetry);
        }

        public ContinuousBuildScheduler Scheduler { get; }

        public List<bool> CanProduceChanges { get; } = [];

        public int Builds => _builds;

        public bool QueueEmpty
        {
            get => _queueEmpty;
            set => _queueEmpty = value;
        }

        /// <summary>Lets the parked waiter check the queue again.</summary>
        public void Retry() => _retry.Release();

        /// <summary>Waits until the scheduler parks before its next retry.</summary>
        public async Task WaitUntilParked() =>
            (await _parked.WaitAsync(HangGuard)).Should().BeTrue("the scheduler should wait for the queue to drain");

        public async Task WaitForBuild() =>
            (await _built.WaitAsync(HangGuard)).Should().BeTrue("the scheduler should build");

        public async Task WaitUntilCancelled() =>
            (await Task.WhenAny(_cancelled.Task, Task.Delay(HangGuard))).Should().Be(_cancelled.Task);

        private async Task WaitForRetry(CancellationToken token)
        {
            _parked.Release();
            try
            {
                await _retry.WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                _cancelled.TrySetResult();
                throw;
            }
        }

        public void Dispose() => Scheduler.Dispose();
    }

    [Test]
    public void Builds_Immediately_When_Idle()
    {
        using Harness harness = new();

        harness.Scheduler.NotifyQueueEmpty();

        harness.Builds.Should().Be(1);
    }

    [Test]
    public void Suggested_Block_Already_Processed_Builds_Immediately()
    {
        using Harness harness = new();

        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: true);

        harness.Builds.Should().Be(1);
    }

    [Test]
    public async Task Suggested_Block_Gates_Build_Until_Queue_Drains()
    {
        using Harness harness = new();
        harness.QueueEmpty = false;

        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: false);
        await harness.WaitUntilParked();
        harness.Builds.Should().Be(0);

        harness.QueueEmpty = true;
        harness.Scheduler.NotifyQueueEmpty();
        harness.Builds.Should().Be(0, "the waiter, not the notification, builds once it checks the queue again");

        harness.Retry();
        await harness.WaitForBuild();
        harness.Builds.Should().Be(1);
    }

    [Test]
    public async Task Multiple_Notifications_While_Gated_Yield_Single_Build()
    {
        using Harness harness = new();
        harness.QueueEmpty = false;

        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: false);
        await harness.WaitUntilParked();
        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: false);
        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: false);
        harness.Builds.Should().Be(0);

        harness.QueueEmpty = true;
        harness.Scheduler.NotifyQueueEmpty();
        harness.Retry();
        await harness.WaitForBuild();

        harness.Builds.Should().Be(1);
    }

    [Test]
    public void Refresh_Tick_Builds_Only_While_Idle()
    {
        using Harness harness = new();

        harness.Scheduler.NotifyRefreshTick();
        harness.Builds.Should().Be(1);

        harness.QueueEmpty = false;
        harness.Scheduler.NotifyRefreshTick();
        harness.Builds.Should().Be(1);
    }

    [Test]
    public async Task Refresh_Tick_Respects_Production_Gate()
    {
        using Harness harness = new();
        harness.QueueEmpty = false;
        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: false);
        await harness.WaitUntilParked();
        harness.QueueEmpty = true;

        // The queue is idle again but the gate is still down: nothing was processed yet.
        harness.Scheduler.NotifyRefreshTick();
        harness.Scheduler.CanTriggerBuild.Should().BeFalse();

        // The waiter checks again, finds the gate still down and parks once more.
        harness.Retry();
        await harness.WaitUntilParked();
        harness.Builds.Should().Be(0);

        harness.Scheduler.NotifyQueueEmpty();
        harness.Retry();
        await harness.WaitForBuild();
        harness.Builds.Should().Be(1);
    }

    [Test]
    public async Task Dispose_Cancels_Pending_Delayed_Build()
    {
        Harness harness = new();
        harness.QueueEmpty = false;
        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: false);
        await harness.WaitUntilParked();

        harness.Dispose();
        await harness.WaitUntilCancelled();
        harness.QueueEmpty = true;
        harness.Retry();

        harness.Builds.Should().Be(0);
    }

    [Test]
    public void Reports_Gate_Transitions()
    {
        using Harness harness = new();

        harness.Scheduler.NotifyBlockSuggested(alreadyProcessed: false);
        harness.Scheduler.NotifyQueueEmpty();

        harness.CanProduceChanges.Should().Equal(false, true);
    }
}

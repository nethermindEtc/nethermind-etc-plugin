// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using Autofac;
using Ethereum.Test.Base;
using Nethermind.Blockchain;
using Nethermind.Consensus.Processing;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Core.Specs;
using Nethermind.Crypto;
using Nethermind.Evm;
using Nethermind.Evm.State;
using Nethermind.Evm.Tracing;
using Nethermind.Evm.TransactionProcessing;
using Nethermind.Int256;
using Nethermind.Serialization.FluentRlp;
using Nethermind.Serialization.Json;
using Nethermind.Serialization.Rlp;
using Nethermind.Specs.ChainSpecStyle;
using Nethermind.TxPool;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// Runs the signed transaction of every case of the ECES state fixtures in a node built as production builds it,
/// and checks the post-state root, the logs hash, and that it is rejected exactly when the fixture expects it.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class StateTests
{
    private static readonly ConcurrentDictionary<string, ConcurrentBag<IContainer>> IdleNodes = new();

    public static IEnumerable<TestCaseData> Fixtures() => EcesFixtures.Files("state_tests");

    [TestCaseSource(nameof(Fixtures))]
    public async Task Fixture(string file)
    {
        Dictionary<string, GeneralStateTestJson> tests =
            new EthereumJsonSerializer().Deserialize<Dictionary<string, GeneralStateTestJson>>(File.ReadAllBytes(file).AsSpan());

        List<string> failures = [];
        int cases = 0;
        foreach ((string name, GeneralStateTestJson test) in tests)
        {
            foreach ((string fork, PostStateJson[] posts) in test.Post!)
            {
                foreach (PostStateJson post in posts)
                {
                    cases++;
                    string id = $"{name} {fork} d{post.Indexes.Data}g{post.Indexes.Gas}v{post.Indexes.Value}";
                    try
                    {
                        failures.AddRange((await Run(test, fork, post)).Select(f => $"{id}: {f}"));
                    }
                    catch (Exception e)
                    {
                        failures.Add($"{id}: {e.GetType().Name}: {e.Message}");
                    }
                }
            }
        }

        Assert.That(cases, Is.Positive, "the fixture file has no case");
        Assert.That(failures, Is.Empty);
    }

    [OneTimeTearDown]
    public async Task DisposeNodes()
    {
        foreach (IContainer node in IdleNodes.Values.SelectMany(nodes => nodes))
        {
            await node.DisposeAsync();
        }
    }

    private static async Task<List<string>> Run(GeneralStateTestJson test, string fork, PostStateJson post)
    {
        ChainSpec chainSpec = EtcNetworks.ForNetwork(fork);
        ulong chainId = Convert.ToUInt64(test.Config!.Chainid, 16);
        if (chainId != chainSpec.ChainId)
        {
            return [$"the fixture is filled for chain {chainId}, the chainspec is chain {chainSpec.ChainId}"];
        }

        IContainer node = await Rent(fork, chainSpec);
        try
        {
            return RunIn(node, test, post);
        }
        finally
        {
            IdleNodes[fork].Add(node);
        }
    }

    // A case never commits its state to the node's database, so the next case can reuse the node.
    private static async ValueTask<IContainer> Rent(string network, ChainSpec chainSpec)
    {
        if (IdleNodes.GetOrAdd(network, _ => []).TryTake(out IContainer? node))
        {
            return node;
        }

        // The fixtures run a fork at a time, so the idle nodes of other forks are no longer needed.
        foreach ((string other, ConcurrentBag<IContainer> idle) in IdleNodes)
        {
            while (other != network && idle.TryTake(out IContainer? evicted))
            {
                await evicted.DisposeAsync();
            }
        }

        return EtcNode.Build(chainSpec, builder => builder.AddSingleton<IBlockhashProvider>(new ConventionalBlockhashProvider()));
    }

    private static List<string> RunIn(IContainer node, GeneralStateTestJson test, PostStateJson post)
    {
        ISpecProvider specProvider = node.Resolve<ISpecProvider>();
        IMainProcessingContext processing = node.Resolve<IMainProcessingContext>();
        IWorldState state = processing.WorldState;

        GeneralStateTestEnvJson env = test.Env!;
        BlockHeader header = new(
            env.PreviousHash ?? Keccak.Zero,
            Keccak.OfAnEmptySequenceRlp,
            env.CurrentCoinbase,
            env.CurrentDifficulty,
            env.CurrentNumber,
            env.CurrentGasLimit,
            env.CurrentTimestamp,
            []);
        IReleaseSpec spec = specProvider.GetSpec(header);

        using IDisposable scope = state.BeginScope(null);
        foreach ((Address address, AccountState account) in test.Pre!)
        {
            foreach ((UInt256 slot, byte[] value) in account.Storage)
            {
                state.Set(new StorageCell(address, slot), new UInt256(value, isBigEndian: true));
            }

            state.CreateAccount(address, account.Balance, account.Nonce);
            state.InsertCode(address, account.Code, specProvider.GenesisSpec);
        }

        // As genesis, so that EIP-161 keeps the empty accounts of the pre-state.
        state.Commit(specProvider.GenesisSpec, isGenesis: true);
        Snapshot beforeTransaction = state.TakeSnapshot(newTransactionStart: true);

        LogsTracer tracer = new();
        string? rejection = Execute(node, post, test.Transaction!, header, spec, processing.TransactionProcessor, tracer);
        if (rejection is null)
        {
            state.Commit(spec);
            // The fixtures are filled with a block reward of zero, which still creates or touches the beneficiary.
            state.AddToBalanceAndCreateIfNotExists(header.Beneficiary!, UInt256.Zero, spec);
            state.Commit(spec);
        }
        else
        {
            state.Restore(beforeTransaction);
        }

        state.RecalculateStateRoot();

        List<string> failures = [];
        if (rejection is null && post.ExpectException is not null)
        {
            failures.Add($"the transaction ran, expected {post.ExpectException}");
        }

        if (rejection is not null && post.ExpectException is null)
        {
            failures.Add($"the transaction was rejected: {rejection}");
        }

        if (state.StateRoot != post.Hash)
        {
            failures.Add($"state root {state.StateRoot}, expected {post.Hash}");
        }

        if (tracer.LogsHash != post.Logs)
        {
            failures.Add($"logs hash {tracer.LogsHash}, expected {post.Logs}");
        }

        return failures;
    }

    /// <returns>Why the transaction was rejected, or <c>null</c> if it ran.</returns>
    private static string? Execute(IContainer node, PostStateJson post, TransactionJson json, BlockHeader header, IReleaseSpec spec,
        ITransactionProcessor transactionProcessor, ITxTracer tracer)
    {
        Transaction transaction;
        try
        {
            transaction = Rlp.Decode<Transaction>(post.Txbytes, RlpBehaviors.SkipTypedWrapping);
        }
        catch (RlpReaderException e)
        {
            return $"txbytes do not decode: {e.Message}";
        }

        ValidationResult wellFormed = node.Resolve<ITxValidator>().IsWellFormed(transaction, spec, header.GasLimit);
        if (!wellFormed)
        {
            return wellFormed.Error ?? "not well formed";
        }

        transaction.SenderAddress = node.Resolve<IEthereumEcdsa>().RecoverAddress(transaction);
        if (transaction.SenderAddress is null)
        {
            return "no sender recovers from the signature";
        }

        if (transaction.SenderAddress != json.Sender)
        {
            return $"the signature recovers {transaction.SenderAddress}, the fixture's sender is {json.Sender}";
        }

        TransactionResult result = transactionProcessor.Execute(transaction, new BlockExecutionContext(header, spec), tracer);
        return result.TransactionExecuted ? null : result.ErrorDescription;
    }

    // The fixtures carry no ancestor hashes: they are filled with the hash of block n as keccak256 of its decimal
    // string, as core-geth's state test runner does.
    private sealed class ConventionalBlockhashProvider : IBlockhashProvider
    {
        public Hash256? GetBlockhash(BlockHeader currentBlock, ulong number, IReleaseSpec spec) =>
            number >= currentBlock.Number || currentBlock.Number - number > 256
                ? null
                : Keccak.Compute(number.ToString());

        public Task Prefetch(BlockHeader currentBlock, CancellationToken token) => Task.CompletedTask;
    }

    private sealed class LogsTracer : TxTracer
    {
        private LogEntry[] _logs = [];

        public override bool IsTracingReceipt => true;

        public Hash256 LogsHash => Keccak.Compute(Rlp.Encode(_logs));

        public override void MarkAsSuccess(Address recipient, in GasConsumed gasSpent, byte[] output, LogEntry[] logs, Hash256? stateRoot = null) =>
            _logs = logs;

        public override void MarkAsFailed(Address recipient, in GasConsumed gasSpent, byte[] output, string? error, Hash256? stateRoot = null) =>
            _logs = [];
    }
}

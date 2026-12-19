// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Autofac;
using Ethereum.Test.Base;
using Nethermind.Blockchain;
using Nethermind.Blockchain.Find;
using Nethermind.Consensus;
using Nethermind.Consensus.Processing;
using Nethermind.Consensus.Validators;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Core.Exceptions;
using Nethermind.Core.Extensions;
using Nethermind.Core.Specs;
using Nethermind.Evm.State;
using Nethermind.Int256;
using Nethermind.Serialization.FluentRlp;
using Nethermind.Serialization.Json;
using Nethermind.Serialization.Rlp;
using Nethermind.Specs.ChainSpecStyle;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// Imports the blocks of every ECES blockchain fixture into a node built as production builds it, with the plugin's
/// module, and checks that it reaches the fixture's last block and post-state, rejecting exactly the blocks the
/// fixture marks invalid.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class BlockchainTests
{
    private static readonly TimeSpan GenesisTimeout = TimeSpan.FromSeconds(30);

    public static IEnumerable<TestCaseData> Fixtures() => EcesFixtures.Files("blockchain_tests");

    [TestCaseSource(nameof(Fixtures))]
    public async Task Fixture(string file)
    {
        Dictionary<string, BlockchainTestJson> tests =
            new EthereumJsonSerializer().Deserialize<Dictionary<string, BlockchainTestJson>>(File.ReadAllBytes(file).AsSpan());

        List<string> failures = [];
        foreach ((string name, BlockchainTestJson test) in tests)
        {
            try
            {
                failures.AddRange((await Run(test)).Select(f => $"{name}: {f}"));
            }
            catch (Exception e)
            {
                failures.Add($"{name}: {e.GetType().Name}: {e.Message}");
            }
        }

        Assert.That(failures, Is.Empty);
    }

    private static async Task<List<string>> Run(BlockchainTestJson test)
    {
        List<string> failures = [];
        ChainSpec chainSpec = EtcNetworks.ForNetwork(test.Network!);
        await using IContainer container = EtcNode.Build(chainSpec);

        ISpecProvider specProvider = container.Resolve<ISpecProvider>();
        IMainProcessingContext processing = container.Resolve<IMainProcessingContext>();
        IWorldState state = processing.WorldState;
        IBlockTree blockTree = container.Resolve<IBlockTree>();
        IBlockValidator blockValidator = container.Resolve<IBlockValidator>();
        BlockDecoder blockDecoder = container.Resolve<BlockDecoder>();

        // Blocks are processed on the processor's thread: both collections are guarded by failures.
        Dictionary<Hash256, string?> expectedExceptions = [];
        ((BlockchainProcessor)processing.BlockchainProcessor).BlockRemoved += (_, args) =>
        {
            if (args.ProcessingResult == ProcessingResult.Success) return;
            lock (failures)
            {
                if (!expectedExceptions.TryGetValue(args.BlockHash, out string? expected) || expected is null)
                {
                    failures.Add($"block {args.BlockHash} failed processing: {args.Message ?? args.Exception?.Message ?? args.ProcessingResult.ToString()}");
                }
            }
        };

        processing.BlockProcessingQueue.Start();
        try
        {
            using (state.BeginScope(null))
            {
                GeneralStateTestBase.InitializeTestState(test.Pre!, state, specProvider);
                Block genesis = test.GenesisRlp is null
                    ? new Block(JsonToEthereumTest.Convert(test.GenesisBlockHeader))
                    : Decode(blockDecoder, Bytes.FromHexString(test.GenesisRlp));
                if (genesis.Hash != new Hash256(test.GenesisBlockHeader!.Hash))
                {
                    return [$"genesis hash {genesis.Hash}, expected {test.GenesisBlockHeader.Hash}"];
                }

                if (!await ProcessGenesis(blockTree, genesis))
                {
                    return ["the genesis block was not processed"];
                }
            }

            foreach ((TestBlockJson block, int index) in test.Blocks!.Select((b, i) => (b, i)))
            {
                ImportBlock(block, index, blockDecoder, blockValidator, blockTree, expectedExceptions, failures);
            }
        }
        finally
        {
            await processing.BlockProcessingQueue.StopAsync(true);
        }

        Block? head = blockTree.RetrieveHeadBlock();
        Hash256 lastBlockHash = new(test.LastBlockHash!);
        if (head?.Hash != lastBlockHash)
        {
            failures.Add($"head {head?.Hash}, expected {lastBlockHash}");
        }
        else
        {
            using (state.BeginScope(head.Header))
            {
                failures.AddRange(CompareState(test, state));
            }
        }

        return failures;
    }

    private static async Task<bool> ProcessGenesis(IBlockTree blockTree, Block genesis)
    {
        TaskCompletionSource processed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnNewHead(object? sender, BlockEventArgs args)
        {
            if (args.Block.Number == 0) processed.TrySetResult();
        }

        blockTree.NewHeadBlock += OnNewHead;
        try
        {
            blockTree.SuggestBlock(genesis);
            return await Task.WhenAny(processed.Task, Task.Delay(GenesisTimeout)) == processed.Task;
        }
        finally
        {
            blockTree.NewHeadBlock -= OnNewHead;
        }
    }

    /// <summary>
    /// Imports one block as a peer's block reaches the node: decoded, validated against its parent, then suggested
    /// for processing. A block the fixture marks invalid must be refused at one of these steps or by processing.
    /// </summary>
    private static void ImportBlock(TestBlockJson json, int index, BlockDecoder decoder, IBlockValidator validator, IBlockTree blockTree,
        Dictionary<Hash256, string?> expectedExceptions, List<string> failures)
    {
        string? expected = json.ExpectException;
        Block block;
        try
        {
            block = Decode(decoder, Bytes.FromHexString(json.Rlp!));
        }
        catch (Exception e)
        {
            if (expected is null) lock (failures) failures.Add($"block {index} does not decode: {e.Message}");
            return;
        }

        lock (failures) expectedExceptions[block.Hash!] = expected;
        BlockHeader? parent = blockTree.FindHeader(block.ParentHash!, BlockTreeLookupOptions.None);
        if (parent is null)
        {
            if (expected is null) lock (failures) failures.Add($"block {index} ({block.Hash}) has no known parent");
            return;
        }

        if (!validator.ValidateSuggestedBlock(block, parent, out string? error))
        {
            if (expected is null) lock (failures) failures.Add($"block {index} ({block.Hash}) rejected: {error}");
            return;
        }

        try
        {
            blockTree.SuggestBlock(block);
        }
        catch (InvalidBlockException e)
        {
            if (expected is null) lock (failures) failures.Add($"block {index} ({block.Hash}) rejected: {e.Message}");
        }
    }

    private static Block Decode(BlockDecoder decoder, byte[] rlp)
    {
        RlpReader reader = new(rlp);
        return decoder.DecodeComplete(ref reader);
    }

    private static IEnumerable<string> CompareState(BlockchainTestJson test, IWorldState state)
    {
        if (test.PostStateHash is not null && test.PostStateHash != state.StateRoot)
        {
            yield return $"state root {state.StateRoot}, expected {test.PostStateHash}";
        }

        if (test.PostState is null)
        {
            yield break;
        }

        foreach (Address removed in test.Pre!.Keys.Where(a => !test.PostState.ContainsKey(a)))
        {
            if (state.AccountExists(removed)) yield return $"{removed} exists, expected removed";
        }

        foreach ((Address address, AccountState expected) in test.PostState)
        {
            if (!state.AccountExists(address))
            {
                yield return $"{address} does not exist";
                continue;
            }

            if (state.GetBalance(address) != expected.Balance) yield return $"{address} balance {state.GetBalance(address)}, expected {expected.Balance}";
            if (state.GetNonce(address) != expected.Nonce) yield return $"{address} nonce {state.GetNonce(address)}, expected {expected.Nonce}";
            if (!Bytes.AreEqual(state.GetCodeSpan(address), expected.Code)) yield return $"{address} code differs";

            IEnumerable<UInt256> slots = expected.Storage.Keys
                .Concat(test.Pre.TryGetValue(address, out AccountState? pre) ? pre.Storage.Keys : []);
            foreach (UInt256 slot in slots.Distinct())
            {
                state.Get(new StorageCell(address, slot), out UInt256 actual);
                UInt256 want = expected.Storage.TryGetValue(slot, out byte[]? value) ? new UInt256(value, isBigEndian: true) : UInt256.Zero;
                if (actual != want) yield return $"{address} storage {slot}: {actual}, expected {want}";
            }
        }
    }
}

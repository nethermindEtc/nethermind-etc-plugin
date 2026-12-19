// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Autofac;
using Nethermind.Api;
using Nethermind.Blockchain;
using Nethermind.Consensus.Processing;
using Nethermind.Consensus.Rewards;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Core.Specs;
using Nethermind.Core.Test.Builders;
using Nethermind.EthereumClassic.Config;
using Nethermind.EthereumClassic.GenesisFormat;
using Nethermind.Evm.State;
using Nethermind.Int256;
using Nethermind.Logging;
using Nethermind.Merge.Plugin;
using Nethermind.Network;
using Nethermind.Serialization.Json;
using Nethermind.Specs;
using Nethermind.Specs.ChainSpecStyle;
using Nethermind.Synchronization;
using NSubstitute;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// The conformance checks of the Ethereum Classic genesis format, on files Nethermind loads as it loads a
/// <c>--Init.ChainSpecPath</c>, and the plugin then replaces.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.All)]
public class GenesisFormatTests
{
    private static readonly (ulong Block, uint Hash)[] MainnetForkIds =
    [
        (0, 0xfc64ec04), (1_150_000, 0x97c2c34c), (2_500_000, 0xdb06803f), (3_000_000, 0xaff4bed4),
        (5_000_000, 0xf79a63c0), (5_900_000, 0x744899d6), (8_772_000, 0x518b59c6), (9_573_000, 0x7ba22882),
        (10_500_839, 0x9007bfcc), (11_700_000, 0xdb63a1ca), (13_189_133, 0x0f6bf187), (14_525_000, 0x7fd1bb25),
        (19_250_000, 0xbe46d57c),
    ];

    private static readonly (ulong Block, uint Hash)[] MordorForkIds =
    [
        (0, 0x175782aa), (301_243, 0x604f6ee1), (999_983, 0xf42f5539), (2_520_000, 0x66b5c286),
        (3_985_893, 0x92b323e0), (5_520_000, 0x8c9b1797), (9_957_000, 0x3a6b00d7),
    ];

    /// <summary>
    /// Read by Nethermind and not by the plugin, whose reward calculator replaces the one that reads it; the
    /// rewards themselves are compared rule by rule.
    /// </summary>
    private static readonly HashSet<string> UnreadSpecProperties = [nameof(IReleaseSpec.BlockReward)];

    public static IEnumerable<TestCaseData> Networks()
    {
        yield return new TestCaseData("mainnet", "classic.json", "0xd4e56740f876aef8c010b86a40d5f56745a118d0906a34e69aec8c0db1cb8fa3", MainnetForkIds)
            .SetArgDisplayNames("mainnet");
        yield return new TestCaseData("mordor", "mordor.json", "0xa68ebde7932eccb177d38d55dcc6461a019dd795a681e59b5a3e4f3a7259a3f1", MordorForkIds)
            .SetArgDisplayNames("mordor");
    }

    [TestCaseSource(nameof(Networks))]
    public async Task Has_the_genesis_hash_of_the_network(string network, string preset, string hash, (ulong, uint)[] forkIds)
    {
        Assert.That(await GenesisHash(LoadAsNethermindDoes(GenesisFile(network))), Is.EqualTo(new Hash256(hash)));
    }

    [TestCaseSource(nameof(Networks))]
    public void Has_the_fork_ids_of_the_network(string network, string preset, string hash, (ulong Block, uint Hash)[] forkIds)
    {
        ChainSpec chainSpec = LoadAsNethermindDoes(GenesisFile(network));
        ForkInfo forkInfo = ForkInfoOf(chainSpec, new Hash256(hash));

        using (Assert.EnterMultipleScope())
        {
            for (int i = 0; i < forkIds.Length; i++)
            {
                ulong next = i + 1 < forkIds.Length ? forkIds[i + 1].Block : 0;
                Assert.That(forkInfo.GetForkId(forkIds[i].Block, 0), Is.EqualTo(new ForkId(forkIds[i].Hash, next)), $"at {forkIds[i].Block}");
                if (forkIds[i].Block > 0)
                {
                    Assert.That(forkInfo.GetForkId(forkIds[i].Block - 1, 0), Is.EqualTo(new ForkId(forkIds[i - 1].Hash, forkIds[i].Block)), $"at {forkIds[i].Block - 1}");
                }
            }
        }
    }

    [TestCaseSource(nameof(Networks))]
    public void Has_the_rules_of_the_preset_at_each_activation(string network, string preset, string hash, (ulong, uint)[] forkIds)
    {
        ChainSpec loaded = LoadAsNethermindDoes(GenesisFile(network));
        ChainSpec expected = LoadPreset(preset);
        ChainSpecBasedSpecProvider loadedSpecs = new(loaded);
        ChainSpecBasedSpecProvider expectedSpecs = new(expected);
        EtchashChainSpecEngineParameters loadedEngine = Engine(loaded);
        EtchashChainSpecEngineParameters expectedEngine = Engine(expected);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.ChainId, Is.EqualTo(expected.ChainId));
            Assert.That(loaded.NetworkId, Is.EqualTo(expected.NetworkId));
            Assert.That(loaded.SealEngineType, Is.EqualTo(expected.SealEngineType));
            Assert.That(loadedEngine.Ecip1017EraRounds, Is.EqualTo(expectedEngine.Ecip1017EraRounds));

            foreach (ulong block in ActivationBlocks(EtcGenesisFormat.Read(File.ReadAllBytes(GenesisFile(network)))!))
            {
                CompareSpecs(loadedSpecs.GetSpec(new ForkActivation(block)), expectedSpecs.GetSpec(new ForkActivation(block)), block);
                CompareRules(loadedSpecs, loadedEngine, expectedSpecs, expectedEngine, block);
            }

            for (ulong era = 1; era <= 3; era++)
            {
                ulong start = era * expectedEngine.Ecip1017EraRounds + 1;
                CompareRewards(loadedEngine, expectedEngine, start - 1);
                CompareRewards(loadedEngine, expectedEngine, start);
            }
        }
    }

    [Test]
    public async Task Loads_wasp_devnet_0()
    {
        using TempFile file = new(GenesisFiles.WaspDevnet0());
        ChainSpec chainSpec = LoadAsNethermindDoes(file.Path);
        Hash256 genesisHash = await GenesisHash(chainSpec);
        ForkInfo forkInfo = ForkInfoOf(chainSpec, genesisHash);
        ChainSpecBasedSpecProvider specs = new(chainSpec);
        IReleaseSpec spiral = specs.GetSpec(new ForkActivation(99));
        IReleaseSpec wasp = specs.GetSpec(new ForkActivation(100));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(genesisHash, Is.EqualTo(new Hash256("0x4ae796ad25dfc961be00469749ee356b1433acdde5d13e6b0befa019514663e8")));
            Assert.That(forkInfo.GetForkId(99, 0), Is.EqualTo(new ForkId(0x3e50e531, 100)));
            Assert.That(forkInfo.GetForkId(100, 0), Is.EqualTo(new ForkId(0x259dae6b, 0)));
            Assert.That(spiral.IsEip1559Enabled || spiral.IsEip1153Enabled || spiral.IsEip7702Enabled, Is.False);
            Assert.That(wasp.IsEip1559Enabled && wasp.IsEip1153Enabled && wasp.IsEip5656Enabled && wasp.IsEip6780Enabled && wasp.IsEip7702Enabled, Is.True);
            Assert.That(wasp.BaseFeeCalculator, Is.SameAs(ZeroBaseFeeCalculator.Instance));
        }
    }

    [Test]
    public void Never_activates_a_fork_the_file_leaves_out()
    {
        JsonObject json = GenesisFiles.Mordor();
        JsonObject config = json["config"]!.AsObject();
        foreach (string key in config.Select(p => p.Key).Where(k => k.EndsWith("Block", StringComparison.Ordinal) && k is not ("homesteadBlock" or "spiralBlock")).ToList())
        {
            config.Remove(key);
        }

        using TempFile file = new(json);
        ChainSpec chainSpec = LoadAsNethermindDoes(file.Path);
        ChainSpecBasedSpecProvider specs = new(chainSpec);
        IReleaseSpec spec = specs.GetSpec(new ForkActivation(100_000_000));
        EtchashChainSpecEngineParameters engine = Engine(chainSpec);
        // A parent with uncles one second earlier: Homestead adds parent / 2048, EIP-100 twice that.
        BlockHeader parent = Build.A.BlockHeader.WithNumber(4_999_999).WithTimestamp(1_000_000).WithDifficulty(0x400000000)
            .WithUnclesHash(Keccak.Zero).TestObject;
        BlockHeader header = Build.A.BlockHeader.WithNumber(5_000_000).WithTimestamp(1_000_001).TestObject;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(spec.IsEip2Enabled, Is.True);
            Assert.That(spec.IsEip150Enabled, Is.False);
            Assert.That(spec.IsEip155Enabled, Is.False);
            Assert.That(spec.IsEip160Enabled, Is.False);
            Assert.That(spec.IsEip158Enabled, Is.False);
            Assert.That(spec.IsEip140Enabled, Is.False);
            Assert.That(spec.IsEip145Enabled, Is.False);
            Assert.That(spec.IsEip1884Enabled, Is.False);
            Assert.That(spec.IsEip2929Enabled, Is.False);
            Assert.That(spec.IsEip3529Enabled, Is.False);
            Assert.That(spec.IsEip3855Enabled, Is.True);
            Assert.That(spec.IsEip100Enabled, Is.False);
            Assert.That(engine.DieHardTransition, Is.Null);
            Assert.That(engine.GothamTransition, Is.Null);
            Assert.That(engine.Ecip1041Transition, Is.Null);
            Assert.That(engine.Ecip1099Transition, Is.Null);
            Assert.That(Difficulty(specs, engine).Calculate(header, parent),
                Is.EqualTo((UInt256)0x400000000 + 0x400000000 / 2048 + ((UInt256)1 << (5_000_000 / 100_000 - 2))));
            Assert.That(Epochs(engine).GetCacheEpoch(100_000_000), Is.EqualTo(new EtchashCacheEpoch(3_333, 3_333)));
            Assert.That(Rewards(engine, Build.A.Block.WithNumber(100_000_000).TestObject),
                Is.EqualTo(new[] { $"{Address.Zero} 5000000000000000000 Block" }));
        }
    }

    [Test]
    public void Never_activates_Homestead_the_file_leaves_out()
    {
        JsonObject json = GenesisFiles.Mordor();
        JsonObject config = json["config"]!.AsObject();
        foreach (string key in config.Select(p => p.Key).Where(k => k.EndsWith("Block", StringComparison.Ordinal) && k != "spiralBlock").ToList())
        {
            config.Remove(key);
        }

        using TempFile file = new(json);
        ChainSpec chainSpec = LoadAsNethermindDoes(file.Path);
        ChainSpecBasedSpecProvider specs = new(chainSpec);
        // Thirty seconds after its parent: Frontier subtracts parent / 2048, Homestead twice that.
        BlockHeader parent = Build.A.BlockHeader.WithNumber(4_999_999).WithTimestamp(1_000_000).WithDifficulty(0x400000000).TestObject;
        BlockHeader header = Build.A.BlockHeader.WithNumber(5_000_000).WithTimestamp(1_000_030).TestObject;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(specs.GetSpec(new ForkActivation(100_000_000)).IsEip2Enabled, Is.False);
            Assert.That(chainSpec.HomesteadBlockNumber, Is.Null);
            Assert.That(Difficulty(specs, Engine(chainSpec)).Calculate(header, parent),
                Is.EqualTo((UInt256)0x400000000 - 0x400000000 / 2048 + ((UInt256)1 << (5_000_000 / 100_000 - 2))));
        }
    }

    [Test]
    public async Task Ignores_the_keys_and_fields_it_does_not_know()
    {
        JsonObject json = GenesisFiles.Mordor();
        json["config"]!["fooBlock"] = 0;
        json["config"]!["ethash"] = new JsonObject();
        json["config"]!["comment"] = "devnet";
        // The forks of go-ethereum up to Shanghai, which give Nethermind's genesis block a base fee and a withdrawals root.
        foreach (string key in new[] { "eip150Block", "eip155Block", "eip158Block", "byzantiumBlock", "constantinopleBlock", "petersburgBlock", "istanbulBlock", "berlinBlock", "londonBlock", "shanghaiTime" })
        {
            json["config"]![key] = 0;
        }

        json["baseFeePerGas"] = "0x1";
        json["foo"] = "bar";
        json["bootnodes"] = new JsonArray($"enode://{new string('1', 128)}@127.0.0.1:30303");
        using TempFile file = new(json);
        ChainSpec chainSpec = LoadAsNethermindDoes(file.Path);
        Hash256 genesisHash = await GenesisHash(chainSpec);
        ForkInfo forkInfo = ForkInfoOf(chainSpec, genesisHash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(genesisHash, Is.EqualTo(new Hash256("0xa68ebde7932eccb177d38d55dcc6461a019dd795a681e59b5a3e4f3a7259a3f1")));
            Assert.That(forkInfo.GetForkId(0, 0), Is.EqualTo(new ForkId(0x175782aa, 301_243)));
            Assert.That(forkInfo.GetForkId(9_957_000, 0), Is.EqualTo(new ForkId(0x3a6b00d7, 0)));
            Assert.That(new ChainSpecFileLoader(new EthereumJsonSerializer(), LimboLogs.Instance).LoadEmbeddedOrFromFile(file.Path).Bootnodes, Has.Length.EqualTo(1));
            Assert.That(chainSpec.Bootnodes, Is.Empty);
        }
    }

    [Test]
    public void Reads_the_mix_hash_from_mixhash()
    {
        JsonObject json = GenesisFiles.Mordor();
        json["mixhash"] = $"0x{new string('0', 63)}1";
        using TempFile file = new(json);

        Assert.That(LoadAsNethermindDoes(file.Path).Genesis!.Header.MixHash, Is.EqualTo(new Hash256($"0x{new string('0', 63)}1")));
    }

    [Test]
    public void Takes_the_network_id_of_Init_NetworkId()
    {
        ChainSpec chainSpec = new ChainSpecFileLoader(new EthereumJsonSerializer(), LimboLogs.Instance).LoadEmbeddedOrFromFile(GenesisFile("mordor"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(EtcGenesisChainSpec.TryReplace(chainSpec, new InitConfig { ChainSpecPath = GenesisFile("mordor"), NetworkId = 1234 }), Is.True);
            Assert.That(chainSpec.NetworkId, Is.EqualTo(1234));
        }
    }

    [Test]
    public void Leaves_other_files_alone()
    {
        JsonObject withoutConfig = GenesisFiles.Mordor();
        withoutConfig.Remove("config");
        using TempFile file = new(withoutConfig);
        ChainSpec chainSpec = LoadPreset("classic.json");
        ChainParameters parameters = chainSpec.Parameters;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(EtcGenesisChainSpec.TryReplace(chainSpec, new InitConfig { ChainSpecPath = Path.Combine(AppContext.BaseDirectory, "classic.json") }), Is.False);
            Assert.That(EtcGenesisChainSpec.TryReplace(chainSpec, new InitConfig { ChainSpecPath = file.Path }), Is.False);
            Assert.That(chainSpec.Parameters, Is.SameAs(parameters));
        }
    }

    private static IEnumerable<ulong> ActivationBlocks(EtcGenesisConfig config) =>
        config.Forks.Values.Prepend(0UL).SelectMany(b => b == 0 ? [0UL] : new[] { b - 1, b }).Distinct().Order();

    private static void CompareSpecs(IReleaseSpec loaded, IReleaseSpec expected, ulong block)
    {
        foreach (PropertyInfo property in typeof(ReleaseSpec).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || UnreadSpecProperties.Contains(property.Name)) continue;
            object? loadedValue = property.GetValue(loaded);
            object? expectedValue = property.GetValue(expected);
            // A service, such as the base fee calculator, is the same rule when it is of the same type.
            if (property.PropertyType.IsInterface)
            {
                loadedValue = loadedValue?.GetType();
                expectedValue = expectedValue?.GetType();
            }

            Assert.That(loadedValue, Is.EqualTo(expectedValue), $"{property.Name} at {block}");
        }
    }

    private static void CompareRules(
        ISpecProvider loadedSpecs, EtchashChainSpecEngineParameters loadedEngine,
        ISpecProvider expectedSpecs, EtchashChainSpecEngineParameters expectedEngine,
        ulong block)
    {
        if (block > 0)
        {
            foreach (bool withUncles in new[] { false, true })
            {
                BlockHeader parent = Build.A.BlockHeader.WithNumber(block - 1).WithTimestamp(1_000_000).WithDifficulty(0x400000000)
                    .WithUnclesHash(withUncles ? Keccak.Zero : Keccak.OfAnEmptySequenceRlp).TestObject;
                BlockHeader header = Build.A.BlockHeader.WithNumber(block).WithTimestamp(1_000_005).TestObject;
                Assert.That(Difficulty(loadedSpecs, loadedEngine).Calculate(header, parent),
                    Is.EqualTo(Difficulty(expectedSpecs, expectedEngine).Calculate(header, parent)), $"difficulty at {block}");
            }
        }

        CompareRewards(loadedEngine, expectedEngine, block);
        Assert.That(Epochs(loadedEngine).GetCacheEpoch(block), Is.EqualTo(Epochs(expectedEngine).GetCacheEpoch(block)), $"Etchash epoch at {block}");
    }

    private static void CompareRewards(EtchashChainSpecEngineParameters loaded, EtchashChainSpecEngineParameters expected, ulong block)
    {
        Block withUncle = block < 2
            ? Build.A.Block.WithNumber(block).TestObject
            : Build.A.Block.WithNumber(block).WithUncles(Build.A.BlockHeader.WithNumber(block - 2).WithBeneficiary(TestItem.AddressB).TestObject).TestObject;
        Assert.That(Rewards(loaded, withUncle), Is.EqualTo(Rewards(expected, withUncle)), $"rewards at {block}");
    }

    private static string[] Rewards(EtchashChainSpecEngineParameters engine, Block block) =>
        new EtcRewardCalculator(engine.Ecip1017EraRounds, engine.GothamTransition).CalculateRewards(block)
            .Select(r => $"{r.Address} {r.Value} {r.RewardType}").ToArray();

    private static EtchashDifficultyCalculator Difficulty(ISpecProvider specs, EtchashChainSpecEngineParameters engine) =>
        new(specs, engine.DieHardTransition, engine.GothamTransition, engine.Ecip1041Transition);

    private static EtchashEpochCalculator Epochs(EtchashChainSpecEngineParameters engine) =>
        new(engine.Ecip1099Transition ?? ulong.MaxValue);

    private static EtchashChainSpecEngineParameters Engine(ChainSpec chainSpec) =>
        chainSpec.EngineChainSpecParametersProvider.GetChainSpecParameters<EtchashChainSpecEngineParameters>();

    /// <summary>The genesis file of each network, which <see cref="GenesisFiles"/> builds, written once for the run.</summary>
    private static readonly Dictionary<string, Lazy<TempFile>> NetworkFiles = new()
    {
        ["mainnet"] = new(() => new TempFile(GenesisFiles.Mainnet())),
        ["mordor"] = new(() => new TempFile(GenesisFiles.Mordor())),
    };

    [OneTimeTearDown]
    public void DeleteNetworkFiles()
    {
        foreach (Lazy<TempFile> file in NetworkFiles.Values.Where(f => f.IsValueCreated)) file.Value.Dispose();
    }

    private static string GenesisFile(string network) => NetworkFiles[network].Value.Path;

    /// <summary>A genesis file written to the temporary directory, deleted on disposal.</summary>
    private sealed class TempFile : IDisposable
    {
        public TempFile(JsonObject json)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"genesis-{Guid.NewGuid():N}.json");
            File.WriteAllText(Path, json.ToJsonString());
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }

    /// <summary>Loads <paramref name="path"/> as Nethermind loads <c>--Init.ChainSpecPath</c>, then builds the plugin.</summary>
    private static ChainSpec LoadAsNethermindDoes(string path)
    {
        ChainSpec chainSpec = new ChainSpecFileLoader(new EthereumJsonSerializer(), LimboLogs.Instance).LoadEmbeddedOrFromFile(path);
        MergeConfig mergeConfig = new();
        _ = new EthereumClassicPlugin(chainSpec, new InitConfig { ChainSpecPath = path }, new EtcMiningConfig(), new EtcMessConfig(), new EtcValidationConfig(), mergeConfig);
        Assert.That(chainSpec.SealEngineType, Is.EqualTo("Etchash"));
        Assert.That(mergeConfig.Enabled, Is.False);
        return chainSpec;
    }

    private static ChainSpec LoadPreset(string name) =>
        new ChainSpecLoader(new EthereumJsonSerializer(), LimboLogs.Instance)
            .Load(new MemoryStream(Encoding.UTF8.GetBytes(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)))));

    private static async Task<Hash256> GenesisHash(ChainSpec chainSpec)
    {
        await using IContainer container = EtcNode.Build(chainSpec);
        IMainProcessingContext processing = container.Resolve<IMainProcessingContext>();
        using (processing.WorldState.BeginScope(null))
        {
            return new GenesisBuilder(chainSpec, container.Resolve<ISpecProvider>(), processing.WorldState, processing.TransactionProcessor)
                .Build().Hash!;
        }
    }

    private static ForkInfo ForkInfoOf(ChainSpec chainSpec, Hash256 genesisHash)
    {
        ISyncServer syncServer = Substitute.For<ISyncServer>();
        syncServer.Genesis.Returns(Build.A.BlockHeader.WithHash(genesisHash).TestObject);
        return new ForkInfo(new ChainSpecBasedSpecProvider(chainSpec), syncServer);
    }
}

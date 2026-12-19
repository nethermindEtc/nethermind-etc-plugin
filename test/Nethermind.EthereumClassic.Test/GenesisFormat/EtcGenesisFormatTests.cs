// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Nethermind.EthereumClassic.Eces.Test;
using Nethermind.EthereumClassic.GenesisFormat;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Test.GenesisFormat;

[TestFixture]
public class EtcGenesisFormatTests
{
    [Test]
    public void Recognises_mordor() => IsEtcGenesis(GenesisFiles.Mordor().ToJsonString()).Should().BeTrue();

    [TestCase("""{"config":{"chainId":1,"spiralBlock":0}}""")]
    [TestCase("""{"config":{"chainId":1,"homesteadBlock":0,"gasRepriceBlock":0,"fooBlock":0},"foo":1}""")]
    [TestCase("""{"config":{"chainId":1,"spiralBlock":0,},}""")]
    public void Recognises_a_file_with_a_key_only_this_format_has(string json) => IsEtcGenesis(json).Should().BeTrue();

    [TestCase("""{"config":{"chainId":1,"homesteadBlock":0,"eip150Block":0,"byzantiumBlock":0},"alloc":{}}""")]
    [TestCase("""{"config":{"chainId":1,"homesteadBlock":0},"alloc":{}}""")]
    [TestCase("""{"name":"x","engine":{"Etchash":{}},"params":{"dieHardBlock":0}}""")]
    [TestCase("""{"config":{"dieHardBlock":0}""")]
    [TestCase("""[{"config":{"dieHardBlock":0}}]""")]
    [TestCase("""{"config":{"chainId":1,"SpiralBlock":0}}""")]
    [TestCase("""{"config":{"chainId":1,"spiralBlock":null}}""")]
    [TestCase("""{"config":{"chainId":1,"spiralBlock":"0x0"}}""")]
    [TestCase("""{"config":{"chainId":1,"homesteadBlock":0,"ecip1017EraRounds":"unused","networkId":{}}}""")]
    public void Does_not_recognise_other_files(string json) => IsEtcGenesis(json).Should().BeFalse();

    [Test]
    public void Does_not_recognise_a_file_without_config()
    {
        JsonObject json = GenesisFiles.Mordor();
        json.Remove("config");

        IsEtcGenesis(json.ToJsonString()).Should().BeFalse();
    }

    [Test]
    public void Reads_the_keys_it_knows_and_ignores_the_others()
    {
        EtcGenesisConfig config = Read("""
            {"config":{"chainId":61,"networkId":1,"ecip1017EraRounds":5000000,"homesteadBlock":1150000,"gasRepriceBlock":2500000,"GothamBlock":1,
             "fooBlock":"x","ethash":{},"comment":"devnet","terminalTotalDifficultyPassed":false,"list":[1]}}
            """)!;

        config.Should().BeEquivalentTo(new EtcGenesisConfig(61, 1, 5_000_000,
            new Dictionary<EtcFork, ulong> { [EtcFork.Homestead] = 1_150_000, [EtcFork.GasReprice] = 2_500_000 }));
    }

    [Test]
    public void Reads_a_file_as_deep_as_Nethermind_does()
    {
        string deep = new string('[', 100) + new string(']', 100);

        Read($$"""{"config":{"chainId":1,"spiralBlock":0},"foo":{{deep}}}""").Should().NotBeNull();
    }

    [TestCase("""{"config":{"spiralBlock":0}}""")]
    [TestCase("""{"config":{"chainId":0,"spiralBlock":0}}""")]
    [TestCase("""{"config":{"chainId":"0x1","spiralBlock":0}}""")]
    [TestCase("""{"config":{"chainId":1,"ecip1017EraRounds":0,"spiralBlock":0}}""")]
    [TestCase("""{"config":{"chainId":1,"spiralBlock":0,"dieHardBlock":null}}""")]
    [TestCase("""{"config":{"chainId":1,"spiralBlock":0,"dieHardBlock":"0x0"}}""")]
    [TestCase("""{"config":{"chainId":1,"spiralBlock":0,"dieHardBlock":-1}}""")]
    [TestCase("""{"config":{"chainId":1,"spiralBlock":0,"dieHardBlock":1.5}}""")]
    public void Rejects_a_file_in_this_format_with_an_invalid_known_key(string json)
    {
        Action read = () => Read(json);

        read.Should().Throw<InvalidDataException>();
    }

    [Test]
    public void Defaults_networkId_to_chainId_and_ecip1017EraRounds_to_5000000() =>
        Read("""{"config":{"chainId":63,"spiralBlock":0}}""").Should().BeEquivalentTo(
            new EtcGenesisConfig(63, 63, 5_000_000, new Dictionary<EtcFork, ulong> { [EtcFork.Spiral] = 0 }));

    private static bool IsEtcGenesis(string json) => Read(json) is not null;

    private static EtcGenesisConfig? Read(string json) => EtcGenesisFormat.Read(Encoding.UTF8.GetBytes(json));
}

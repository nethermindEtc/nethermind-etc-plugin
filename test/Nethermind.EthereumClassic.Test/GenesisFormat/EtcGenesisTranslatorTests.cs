// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Nethermind.EthereumClassic.Eces.Test;
using Nethermind.EthereumClassic.GenesisFormat;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Test.GenesisFormat;

[TestFixture]
public class EtcGenesisTranslatorTests
{
    /// <summary>
    /// Keys of the presets the translation leaves out: Nethermind reads Homestead from the engine, the engine's
    /// Spiral keys repeat those of <c>params</c>, the plugin keeps EIP-1559 off, and EIP-2718 and EIP-6049 change no
    /// rule of the Etchash engine. GenesisFormatTests compares the rules of the two at every activation.
    /// </summary>
    private static readonly HashSet<string> UntranslatedParams = ["homesteadTransition", "eip1559Transition", "eip2718Transition", "eip6049Transition"];
    private static readonly HashSet<string> UntranslatedEngine = ["eip3651Transition", "eip3855Transition", "eip3860Transition", "eip6049Transition"];

    public static IEnumerable<TestCaseData> Networks()
    {
        yield return new TestCaseData(GenesisFiles.Mainnet(), "classic.json").SetArgDisplayNames("mainnet");
        yield return new TestCaseData(GenesisFiles.Mordor(), "mordor.json").SetArgDisplayNames("mordor");
    }

    [TestCaseSource(nameof(Networks))]
    public void Sets_the_keys_of_the_preset(JsonObject file, string preset)
    {
        JsonObject chainSpec = EtcGenesisTranslator.ToChainSpec(ConfigOf(file), "test");
        JsonObject expected = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, preset)))!.AsObject();

        Transitions(chainSpec["params"]!).Should().BeEquivalentTo(Transitions(expected["params"]!, UntranslatedParams));
        Transitions(EngineParams(chainSpec)).Should().BeEquivalentTo(Transitions(EngineParams(expected), UntranslatedEngine));
        foreach (string key in new[] { "networkID", "chainId" })
        {
            Number(chainSpec["params"]![key]!).Should().Be(Number(expected["params"]![key]!), key);
        }

        Number(EngineParams(chainSpec)["ecip1017EraRounds"]!).Should().Be(Number(EngineParams(expected)["ecip1017EraRounds"]!));
        chainSpec.Select(p => p.Key).Should().BeEquivalentTo("name", "engine", "params");
    }

    [Test]
    public void Sets_no_key_of_an_absent_fork()
    {
        EtcGenesisConfig mainnet = ConfigOf(GenesisFiles.Mainnet());
        JsonObject chainSpec = EtcGenesisTranslator.ToChainSpec(
            mainnet with { Forks = mainnet.Forks.Where(f => f.Key < EtcFork.Atlantis).ToDictionary() }, "test");

        Transitions(chainSpec["params"]!).Keys.Should().BeEquivalentTo("eip150Transition", "eip155Transition", "eip160Transition");
        Transitions(EngineParams(chainSpec)).Keys.Should().BeEquivalentTo("homesteadTransition", "dieHardTransition", "gothamTransition", "ecip1041Transition");
    }

    private static EtcGenesisConfig ConfigOf(JsonObject file) => EtcGenesisFormat.Read(Encoding.UTF8.GetBytes(file.ToJsonString()))!;

    private static JsonNode EngineParams(JsonNode chainSpec) => chainSpec["engine"]!["Etchash"]!["params"]!;

    private static Dictionary<string, ulong> Transitions(JsonNode parameters, HashSet<string>? untranslated = null) =>
        parameters.AsObject()
            .Where(p => p.Key.EndsWith("Transition", StringComparison.Ordinal) && untranslated?.Contains(p.Key) != true)
            .ToDictionary(p => p.Key, p => Number(p.Value!));

    private static ulong Number(JsonNode hex) => ulong.Parse(hex.GetValue<string>().AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}

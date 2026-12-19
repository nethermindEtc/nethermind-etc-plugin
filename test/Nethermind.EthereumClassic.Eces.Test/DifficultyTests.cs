// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Autofac;
using Nethermind.Consensus;
using Nethermind.Core;
using Nethermind.Core.Crypto;
using Nethermind.Int256;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

/// <summary>
/// Checks the difficulty the node computes against every ECES difficulty vector. The vectors use mainnet block
/// numbers, so they run with the mainnet chainspec.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class DifficultyTests
{
    public static IEnumerable<TestCaseData> Fixtures() => EcesFixtures.Files("difficulty_tests");

    [TestCaseSource(nameof(Fixtures))]
    public async Task Fixture(string file)
    {
        await using IContainer node = EtcNode.Build(EtcNetworks.Mainnet());
        IDifficultyCalculator calculator = node.Resolve<IDifficultyCalculator>();

        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(file));
        List<string> failures = [];
        int vectors = 0;
        foreach (JsonProperty test in document.RootElement.EnumerateObject())
        {
            foreach (JsonProperty network in test.Value.EnumerateObject().Where(n => n.Name != "_info"))
            {
                foreach (JsonProperty vector in network.Value.EnumerateObject())
                {
                    vectors++;
                    ulong number = Number(vector.Value, "currentBlockNumber");
                    if (EtcNetworks.MainnetForkAt(number) != network.Name)
                    {
                        failures.Add($"{vector.Name}: block {number} is not in {network.Name} on mainnet");
                        continue;
                    }

                    BlockHeader parent = new(Keccak.Zero, Number(vector.Value, "parentUncles") == 0 ? Keccak.OfAnEmptySequenceRlp : Keccak.Zero,
                        Address.Zero, Value(vector.Value, "parentDifficulty"), number - 1, 0, Number(vector.Value, "parentTimestamp"), []);
                    BlockHeader header = new(Keccak.Zero, Keccak.OfAnEmptySequenceRlp, Address.Zero, UInt256.Zero, number, 0,
                        Number(vector.Value, "currentTimestamp"), []);

                    UInt256 expected = Value(vector.Value, "currentDifficulty");
                    UInt256 actual = calculator.Calculate(header, parent);
                    if (actual != expected) failures.Add($"{vector.Name}: {actual}, expected {expected}");
                }
            }
        }

        Assert.That(vectors, Is.Positive, "no difficulty vectors in the file");
        Assert.That(failures, Is.Empty);
    }

    private static UInt256 Value(JsonElement vector, string field) => UInt256.Parse(vector.GetProperty(field).GetString()!);

    private static ulong Number(JsonElement vector, string field) => (ulong)Value(vector, field);
}

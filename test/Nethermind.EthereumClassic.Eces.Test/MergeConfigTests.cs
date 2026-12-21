// SPDX-FileCopyrightText: 2026 Ethereum Classic Community
// SPDX-License-Identifier: Apache-2.0

using Nethermind.Api;
using Nethermind.EthereumClassic.Config;
using Nethermind.Merge.Plugin;
using Nethermind.Specs.ChainSpecStyle;
using NUnit.Framework;

namespace Nethermind.EthereumClassic.Eces.Test;

[TestFixture]
public class MergeConfigTests
{
    [Test]
    public void Turns_Merge_off_on_an_Etchash_chain()
    {
        MergeConfig mergeConfig = new();

        _ = new EthereumClassicPlugin(EtcNetworks.Mainnet(), new InitConfig(), new EtcMiningConfig(), new EtcMessConfig(), new EtcValidationConfig(), mergeConfig);

        Assert.That(mergeConfig.Enabled, Is.False);
    }

    [Test]
    public void Leaves_Merge_alone_on_another_chain()
    {
        MergeConfig mergeConfig = new();

        _ = new EthereumClassicPlugin(new ChainSpec(), new InitConfig(), new EtcMiningConfig(), new EtcMessConfig(), new EtcValidationConfig(), mergeConfig);

        Assert.That(mergeConfig.Enabled, Is.True);
    }
}

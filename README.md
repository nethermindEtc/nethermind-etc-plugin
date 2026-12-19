# Nethermind Ethereum Classic Plugin

Plugin to add Ethereum Classic (ETC) support to Nethermind.

## Supported Networks

| Network | Chain ID | Config |
|---------|----------|--------|
| ETC Mainnet | 61 | `classic` |
| Mordor Testnet | 63 | `mordor` |

## Installation

1. Download the plugin from [GitHub Releases](https://github.com/ETCCooperative/nethermind-etc-plugin/releases)
2. Extract to your Nethermind installation:

```bash
# From the release archive
cp Nethermind.EthereumClassic.dll /path/to/nethermind/plugins/
mkdir -p /path/to/nethermind/chainspecs/
cp chainspecs/*.json /path/to/nethermind/chainspecs/
mkdir -p /path/to/nethermind/configs/
cp configs/*.json /path/to/nethermind/configs/
```

## Usage

Nethermind looks up `--config` names in `--configs-dir`, so pass it along with the config:

```bash
# ETC Mainnet
./nethermind --configs-dir configs --config classic

# Mordor Testnet
./nethermind --configs-dir configs --config mordor

# Or with explicit chainspec
./nethermind --Init.ChainSpecPath=chainspecs/classic.json
```

### Sync mode

The `classic` and `mordor` configs snap sync by default, from a pivot block shipped in the config and refreshed on every release. A node that already has a database keeps syncing the way it started. To full sync from genesis instead:

```bash
./nethermind --configs-dir configs --config classic --Sync.FastSync false --Sync.SnapSync false
```

### Custom chainspecs

In a chainspec, an `Etchash` engine transition that is absent never activates: without `homesteadTransition` Homestead never activates, without `eip100bTransition` the difficulty ignores uncles (EIP-100), without `dieHardTransition` the difficulty bomb is never paused, without `gothamTransition` the block reward stays at 5 ETC (the eras of ECIP-1017 start at Gotham), without `ecip1041Transition` the bomb is never removed, and without `ecip1099Transition` the chain keeps Ethash's epochs. A chain without a difficulty bomb sets `ecip1041Transition` to `0x0`, and one whose rewards follow the eras from genesis, like Mordor, sets `gothamTransition` to `0x0`.

## Mining (PoW)

Set the mining mode via `EtcMining.Mode`:

| Mode | Description |
|------|-------------|
| `None` | Mining disabled (default). |
| `Remote` | External miners via the historical getwork protocol (`eth_getWork` / `eth_submitWork`). Block templates are built continuously: on startup, after each chain-head change, and every `EtcMining.WorkRefreshSeconds` (default 4) so pending transactions get picked up. |
| `Local` | Continuous built-in CPU mining, driven by the same template refresh cycle as `Remote`. |
| `Manual` | CPU sealing triggered only by `evm_mine` (requires the `Evm` JSON-RPC module), for dev/test chains that need deterministic block heights. |

Mining also requires `Mining.Enabled = true` and `EtcMining.Coinbase`, the address that receives block rewards. Only the address is needed; the node never holds its private key. `KeyStore.BlockAuthorAccount` is not used by Etchash and is rejected at startup when mining is enabled.

In `Remote` and `Local` modes, `evm_mine` (if the `Evm` JSON-RPC module is enabled) does not mine a block itself; it forces an immediate template rebuild instead of waiting for the next refresh.

### Mining JSON-RPC methods

In `Remote` mode the plugin exposes the classic getwork mining RPC surface under the `eth` namespace (enabled by default):

| Method | Description |
|--------|-------------|
| `eth_getWork` | Returns `[powHash, seedHash, target, blockNumber]` for external miners. |
| `eth_submitWork` | Submits a solution `(nonce, powHash, mixDigest)`; returns `true` if accepted. |
| `eth_submitHashrate` | Records a miner's reported hashrate `(hashRate, id)`; returns `true`. |
| `eth_hashrate` | Returns the aggregated hashrate reported by external miners (each report expires ~10s after its last submission). |
| `eth_mining` | Returns whether the node is mining. |

These methods are only registered in `Remote` mode; in `None` / `Local` / `Manual` they are not available.

## Build from Source

```bash
dotnet build -c Release
dotnet test

# Output: src/Nethermind.EthereumClassic/bin/Release/net10.0/Nethermind.EthereumClassic.dll
```

### Ethereum Classic execution spec fixtures

`scripts/eces-test.sh` runs the fixtures of the [Ethereum Classic execution specifications](https://github.com/classix-dev/ethereum-classic-execution-specs) (ECES) against the plugin: the blockchain fixtures of every fork from Frontier to Spiral and of the transition between each pair of consecutive forks, imported into a node built with the plugin's module; the state fixtures, whose transaction runs alone in such a node; and the difficulty fixtures.

The script downloads the release that `eces-fixtures.sha256` pins and checks its checksum, clones the Nethermind source of the version in `Directory.Packages.props`, which the test project (`test/Nethermind.EthereumClassic.Eces.Test`) builds against, and runs it. `NETHERMIND_SOURCE` names an existing checkout instead, and arguments are passed to the test application. CI runs it on every push to `main` and before an auto-update pull request is opened.

## License

GPL-3.0

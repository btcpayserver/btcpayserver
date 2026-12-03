using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;
using NBitcoin;
using NBitcoin.WalletPolicies;
using NBXplorer.DerivationStrategy;
using static NBitcoin.WalletPolicies.MiniscriptNode;

namespace BTCPayServer
{
    public class DerivationSchemeParser
    {
        public BTCPayNetwork BtcPayNetwork { get; }

        public Network Network => BtcPayNetwork.NBitcoinNetwork;

        public DerivationSchemeParser(BTCPayNetwork expectedNetwork)
        {
            ArgumentNullException.ThrowIfNull(expectedNetwork);
            BtcPayNetwork = expectedNetwork;
        }

        public string GetOutputDescriptor(DerivationSchemeSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);
            // Ordinary descriptors do not describe Elements blinding, even when the
            // script derivation itself looks like a standard Bitcoin strategy.
            if (BtcPayNetwork.NBXplorerNetwork is not { IsElement: false })
                return null;
            if (settings.AccountDerivation is PolicyDerivationStrategy policy)
                return policy.ToString();
            if (settings.AccountDerivation is not StandardDerivationStrategyBase ||
                settings.AccountKeySettings is not { Length: > 0 } keys ||
                keys.Any(k => k?.AccountKey is null || !k.IsFullySetup()))
                return null;

            string KeyExpression(ExtPubKey key)
            {
                var matches = keys.Where(k => k.AccountKey.ExtPubKey == key).ToArray();
                if (matches.Length == 0 ||
                    matches.Any(k => k.GetRootedKeyPath() != matches[0].GetRootedKeyPath()))
                    return null;
                return $"[{matches[0].GetRootedKeyPath()}]{key.GetWif(Network)}/**";
            }

            string ConvertStrategy(DerivationStrategyBase strategy)
            {
                if (strategy.AdditionalOptions.Count != 0)
                    return null;
                switch (strategy)
                {
                    case DirectDerivationStrategy direct:
                        if (direct.Segwit && !Network.Consensus.SupportSegwit)
                            return null;
                        return KeyExpression(direct.Root) is { } key
                            ? $"{(direct.Segwit ? "wpkh" : "pkh")}({key})" : null;
                    case TaprootDerivationStrategy taproot:
                        if (!Network.Consensus.SupportTaproot)
                            return null;
                        return KeyExpression(taproot.Root) is { } trKey ? $"tr({trKey})" : null;
                    case MultisigDerivationStrategy multi:
                        var expressions = multi.Keys.Select(k => KeyExpression(k.ExtPubKey)).ToArray();
                        return expressions.Any(k => k is null) ? null :
                            $"{(multi.LexicographicOrder ? "sortedmulti" : "multi")}({multi.RequiredSignatures},{string.Join(",", expressions)})";
                    case P2SHDerivationStrategy sh:
                        return ConvertStrategy(sh.Inner) is { } inner ? $"sh({inner})" : null;
                    case P2WSHDerivationStrategy wsh:
                        if (!Network.Consensus.SupportSegwit)
                            return null;
                        return ConvertStrategy(wsh.Inner) is { } witness ? $"wsh({witness})" : null;
                    default:
                        return null;
                }
            }

            if (ConvertStrategy(settings.AccountDerivation) is not { } expression)
                return null;
            if (!Miniscript.TryParse(expression, new MiniscriptParsingSettings(Network)
                {
                    Dialect = MiniscriptDialect.BIP388,
                    AllowedParameters = ParameterTypeFlags.None
                }, out _, out var descriptor))
                return null;
            return descriptor.ToString(true);
        }

        [Obsolete("Use ParseOD instead")]
        public (DerivationStrategyBase, RootedKeyPath[]) ParseOutputDescriptor(string str)
        {
            ArgumentNullException.ThrowIfNull(str);
            str = str.Trim();
            try
            {
                return ParseLegacyOutputDescriptor(str);
            }
            catch
            {
                return ParseMiniscript(str);
            }
        }

        static readonly Regex _maybeODRegex = new Regex(@"\(.*?\)", RegexOptions.NonBacktracking);
        public static bool MaybeOD(string xpub) => _maybeODRegex.IsMatch(xpub);
        /// <summary>
        /// Parse an output descriptor into a <see cref="DerivationSchemeSettings"/>
        /// </summary>
        /// <param name="str"></param>
        /// <returns></returns>
        public DerivationSchemeSettings ParseOD(string str)
        {
            ArgumentNullException.ThrowIfNull(str);
            str = str.Trim();
            (DerivationStrategyBase, RootedKeyPath[]) result;
            try
            {
                result = ParseLegacyOutputDescriptor(str);
            }
            catch
            {
                result = ParseMiniscript(str);
            }
            var derivationSchemeSettings = new DerivationSchemeSettings();
            derivationSchemeSettings.AccountOriginal = str.Trim();
            derivationSchemeSettings.AccountDerivation = result.Item1;
            derivationSchemeSettings.AccountKeySettings = result.Item2?.Select((path, i) => new AccountKeySettings()
            {
                RootFingerprint = path?.MasterFingerprint,
                AccountKeyPath = path?.KeyPath,
                AccountKey = result.Item1.GetExtPubKeys().ElementAt(i).GetWif(Network)
            }).ToArray() ?? new AccountKeySettings[result.Item1.GetExtPubKeys().Count()];
            if (result.Item2?.Length > 1)
                derivationSchemeSettings.IsMultiSigOnServer = true;
            var isTaproot = derivationSchemeSettings.AccountDerivation.GetLineFor(DerivationFeature.Deposit).Derive(0).ScriptPubKey.IsScriptType(ScriptType.Taproot);
            derivationSchemeSettings.DefaultIncludeNonWitnessUtxo = !isTaproot;
            return derivationSchemeSettings;
        }

        private (DerivationStrategyBase, RootedKeyPath[]) ParseMiniscript(string str)
        {
            bool ExtractMultisigs(ReadOnlySpan<MiniscriptNode> nodes, [MaybeNullWhen(false)] out BitcoinExtPubKey[] keys, [MaybeNullWhen(false)] out RootedKeyPath[] keyPaths)
            {
                keys = new BitcoinExtPubKey[nodes.Length];
                keyPaths = new RootedKeyPath[nodes.Length];
                int i = 0;
                foreach (var n in nodes)
                {
                    if (n is MultipathNode { Target: HDKeyNode { Key: BitcoinExtPubKey pk, RootedKeyPath: {} kpath }, DepositIndex: 0, ChangeIndex: 1 })
                    {
                        keys[i] = pk;
                        keyPaths[i] = kpath;
                        i++;
                    }
                    else
                    {
                        return false;
                    }
                }
                return true;
            }
            var factory = BtcPayNetwork.NBXplorerNetwork.DerivationStrategyFactory;
            var script = Miniscript.Parse(str, new MiniscriptParsingSettings(Network)
            {
                Dialect = MiniscriptDialect.BIP388,
                AllowedParameters = ParameterTypeFlags.None
            });

            return script.RootNode switch
            {
                // ---Single sigs---
                // Taproot
                TaprootNode
                {
                    InternalKeyNode: MultipathNode multi,
                    ScriptTreeRootNode: null
                } when ExtractMultisigs([multi], out var pks, out var rpks)
                => (factory.CreateDirectDerivationStrategy(pks[0], new()
                {
                    ScriptPubKeyType = ScriptPubKeyType.TaprootBIP86
                }), rpks),

                // P2PKH
                FragmentSingleParameter
                {
                    Descriptor: { Name: "pkh" },
                    X: MultipathNode multi
                } when ExtractMultisigs([multi], out var pks, out var rpks)
                => (factory.CreateDirectDerivationStrategy(pks[0], new()
                {
                    ScriptPubKeyType = ScriptPubKeyType.Legacy
                }), rpks),

                // P2WPKH
                FragmentSingleParameter
                {
                    Descriptor: { Name: "wpkh" },
                    X: MultipathNode multi
                } when ExtractMultisigs([multi], out var pks, out var rpks)
                => (factory.CreateDirectDerivationStrategy(pks[0], new()
                {
                    ScriptPubKeyType = ScriptPubKeyType.Segwit
                }), rpks),

                // Wrapped P2WPKH
                FragmentSingleParameter
                {
                    Descriptor: { Name: "sh" },
                    X: FragmentSingleParameter {
                        Descriptor: { Name: "wpkh" },
                        X: MultipathNode multi
                    }
                } when ExtractMultisigs([multi], out var pks, out var rpks)
                => (factory.CreateDirectDerivationStrategy(pks[0], new()
                {
                    ScriptPubKeyType = ScriptPubKeyType.SegwitP2SH
                }), rpks),

                // ---Multi sigs---
                // Multsig SH
                FragmentSingleParameter
                {
                    Descriptor: { Name: "sh" },
                    X: FragmentUnboundedParameters {
                        Descriptor: { Name: "multi" or "sortedmulti" } desc
                    } multiNode
                } when
                    multiNode.Parameters.ToArray() is
                        [ Value.CountValue { Count: var cnt }, .. { } multis]
                    && ExtractMultisigs(multis, out var pks, out var rpks)
                => (factory.CreateMultiSigDerivationStrategy(pks, cnt, new()
                {
                    ScriptPubKeyType = ScriptPubKeyType.Legacy,
                    KeepOrder = desc.Name == "multi"
                }), rpks),

                // P2WSH
                FragmentSingleParameter
                {
                    Descriptor: { Name: "wsh" },
                    X: FragmentUnboundedParameters {
                        Descriptor: { Name: "multi" or "sortedmulti" } desc
                    } multiNode
                } when
                multiNode.Parameters.ToArray() is
                    [ Value.CountValue { Count: var cnt }, .. { } multis]
                && ExtractMultisigs(multis, out var pks, out var rpks)
                => (factory.CreateMultiSigDerivationStrategy(pks, cnt, new()
                {
                    ScriptPubKeyType = ScriptPubKeyType.Segwit,
                    KeepOrder = desc.Name == "multi"
                }), rpks),

                // Wrapped P2WSH
                FragmentSingleParameter
                {
                    Descriptor: { Name: "sh" },
                    X: FragmentSingleParameter
                    {
                        Descriptor: { Name: "wsh" },
                        X: FragmentUnboundedParameters {
                            Descriptor: { Name: "multi" or "sortedmulti" } desc
                        } multiNode
                    }
                } when
                multiNode.Parameters.ToArray() is
                    [ Value.CountValue { Count: var cnt }, .. { } multis]
                && ExtractMultisigs(multis, out var pks, out var rpks)

                => (factory.CreateMultiSigDerivationStrategy(pks, cnt, new()
                {
                    ScriptPubKeyType = ScriptPubKeyType.SegwitP2SH,
                    KeepOrder = desc.Name == "multi"
                }), rpks),
                _ => ParsePolicy(factory, str)
            };
        }

        private (DerivationStrategyBase, RootedKeyPath[]) ParsePolicy(DerivationStrategyFactory factory, string str)
        {
            var policy = factory.Parse(str) as PolicyDerivationStrategy;
            if (policy is null)
                throw new FormatException("Invalid miniscript derivation");
            var v = new RootKeyPathVisitor();
            policy.Policy.FullDescriptor.Visit(v);
            return (policy, v.RootedKeyPaths.ToArray());
        }

        class RootKeyPathVisitor : MiniscriptVisitor
        {
            public List<RootedKeyPath> RootedKeyPaths { get; set; } = new();
            public override void Visit(MiniscriptNode node)
            {
                // Match all '[12345678]xpub/**'
                if (node is MiniscriptNode.MultipathNode
                        {
                            Target: HDKeyNode hd
                        })
                {
                    RootedKeyPaths.Add(hd.RootedKeyPath);
                }
                else
                {
                    base.Visit(node);
                }
            }
        }


        // Parse output descriptor with bitcoin core format (eg. p2sh(xpub/0/*))
        private (DerivationStrategyBase, RootedKeyPath[]) ParseLegacyOutputDescriptor(string str)
        {
            if (!str.Contains("0/*"))
                throw new FormatException("Invalid output descriptor");
            str = str.Replace("0/*", "**");
            // Strip everything after "#" character
            var hashIndex = str.IndexOf('#');
            if (hashIndex >= 0)
                str = str.Substring(0, hashIndex);
            return ParseMiniscript(str);
        }

        public DerivationStrategyBase Parse(string str)
        {
            ArgumentNullException.ThrowIfNull(str);
            str = str.Trim();
            str = Regex.Replace(str, @"\s+", "");
            HashSet<string> hintedLabels = new HashSet<string>();
            if (!Network.Consensus.SupportSegwit)
            {
                hintedLabels.Add("legacy");
                str = str.Replace("-[p2sh]", string.Empty, StringComparison.OrdinalIgnoreCase);
            }

            try
            {
                return BtcPayNetwork.NBXplorerNetwork.DerivationStrategyFactory.Parse(str);
            }
            catch
            {
            }

            var parts = str.Split('-');
            bool hasLabel = false;
            for (int i = 0; i < parts.Length; i++)
            {
                if (IsLabel(parts[i]))
                {
                    if (!hasLabel)
                    {
                        hintedLabels.Clear();
                        if (!Network.Consensus.SupportSegwit)
                            hintedLabels.Add("legacy");
                    }
                    hasLabel = true;
                    hintedLabels.Add(parts[i].Substring(1, parts[i].Length - 2).ToLowerInvariant());
                    continue;
                }
                try
                {
                    var data = Network.GetBase58CheckEncoder().DecodeData(parts[i]);
                    if (data.Length < 4)
                        continue;
                    var prefix = Utils.ToUInt32(data, false);
                    var standardPrefix = Utils.ToBytes(0x0488b21eU, false);
                    for (int ii = 0; ii < 4; ii++)
                        data[ii] = standardPrefix[ii];

                    var derivationScheme = GetBitcoinExtPubKeyByNetwork(Network, data).ToString();

                    if (BtcPayNetwork.ElectrumMapping.TryGetValue(prefix, out var type))
                    {
                        switch (type)
                        {
                            case DerivationType.Legacy:
                                hintedLabels.Add("legacy");
                                break;
                            case DerivationType.SegwitP2SH:
                                hintedLabels.Add("p2sh");
                                break;
                        }
                    }
                    parts[i] = derivationScheme;
                }
                catch { continue; }
            }

            str = string.Join('-', parts.Where(p => !IsLabel(p)).Concat(hintedLabels.Select(label => $"[{label}]")));
            return BtcPayNetwork.NBXplorerNetwork.DerivationStrategyFactory.Parse(str);
        }

        internal DerivationStrategyBase ParseElectrum(string str)
        {
            ArgumentNullException.ThrowIfNull(str);
            str = str.Trim();
            var data = Network.GetBase58CheckEncoder().DecodeData(str);
            if (data.Length < 4)
                throw new FormatException();
            var prefix = Utils.ToUInt32(data, false);

            var standardPrefix = Utils.ToBytes(0x0488b21eU, false);
            for (int ii = 0; ii < 4; ii++)
                data[ii] = standardPrefix[ii];
            var extPubKey = GetBitcoinExtPubKeyByNetwork(Network, data);
            if (!BtcPayNetwork.ElectrumMapping.TryGetValue(prefix, out var type))
            {
                throw new FormatException();
            }
            if (type == DerivationType.Segwit)
                return new DirectDerivationStrategy(extPubKey, true);
            if (type == DerivationType.Legacy)
                return new DirectDerivationStrategy(extPubKey, false);
            if (type == DerivationType.SegwitP2SH)
                return BtcPayNetwork.NBXplorerNetwork.DerivationStrategyFactory.Parse(extPubKey + "-[p2sh]");
            throw new FormatException();
        }

        public static BitcoinExtPubKey GetBitcoinExtPubKeyByNetwork(Network network, byte[] data)
        {
            try
            {
                return new BitcoinExtPubKey(network.GetBase58CheckEncoder().EncodeData(data), network.NetworkSet.Mainnet).ToNetwork(network);
            }
            catch (Exception)
            {
                return new BitcoinExtPubKey(network.GetBase58CheckEncoder().EncodeData(data), Network.Main).ToNetwork(network);
            }
        }


        private static bool IsLabel(string v)
        {
            return v.StartsWith('[') && v.EndsWith(']');
        }

        /// <summary>
        /// Method to create lists containing possible combinations of an input list of items. This is
        /// basically copied from code by user "jaolho" on this thread:
        /// http://stackoverflow.com/questions/7802822/all-possible-combinations-of-a-list-of-values
        /// </summary>
        /// <typeparam name="T">type of the items on the input list</typeparam>
        /// <param name="inputList">list of items</param>
        /// <param name="minimumItems">minimum number of items wanted in the generated combinations,
        ///                            if zero the empty combination is included,
        ///                            default is one</param>
        /// <param name="maximumItems">maximum number of items wanted in the generated combinations,
        ///                            default is no maximum limit</param>
        /// <returns>list of lists for possible combinations of the input items</returns>
        public static List<List<T>> ItemCombinations<T>(List<T> inputList, int minimumItems = 1,
                                                int maximumItems = int.MaxValue)
        {
            int nonEmptyCombinations = (int)Math.Pow(2, inputList.Count) - 1;
            List<List<T>> listOfLists = new List<List<T>>(nonEmptyCombinations + 1);

            if (minimumItems == 0)  // Optimize default case
                listOfLists.Add(new List<T>());

            for (int i = 1; i <= nonEmptyCombinations; i++)
            {
                List<T> thisCombination = new List<T>(inputList.Count);
                for (int j = 0; j < inputList.Count; j++)
                {
                    if ((i >> j & 1) == 1)
                        thisCombination.Add(inputList[j]);
                }

                if (thisCombination.Count >= minimumItems && thisCombination.Count <= maximumItems)
                    listOfLists.Add(thisCombination);
            }

            return listOfLists;
        }
    }
}

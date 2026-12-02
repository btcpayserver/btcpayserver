using System;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Events;
using BTCPayServer.HostedServices;
using BTCPayServer.Payments;
using BTCPayServer.Security.Greenfield;
using BTCPayServer.Services;
using BTCPayServer.Services.Invoices;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NBitcoin;
using NBXplorer.Models;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BTCPayServer.Tests
{
    [Trait("Integration", "Integration")]
    public class DatabaseTests(ITestOutputHelper helper) : UnitTestBase(helper)
    {
        [Fact]
        public async Task CanConcurrentlyModifyWalletObject()
        {
            var tester = CreateDBTester();
            await tester.MigrateUntil();
            var walletRepo = tester.GetWalletRepository();

            var wid = new WalletObjectId(new WalletId("AAA", "ddd"), "a", "b");
            var all = Enumerable.Range(0, 10)
#pragma warning disable CS0618 // Type or member is obsolete
                .Select(i => walletRepo.ModifyWalletObjectData(wid, o => { o["idx"] = i; }))
#pragma warning restore CS0618 // Type or member is obsolete
                .ToArray();
            foreach (var task in all)
            {
                await task;
            }
        }

        [Fact]
        public async Task CanUpdateWalletObjectCommentsAtomically()
        {
            var tester = CreateDBTester();
            await tester.MigrateUntil();
            var walletRepo = tester.GetWalletRepository();
            var walletId = new WalletId(new string('a', 32), "BTC");
            var ids = new[]
            {
                new WalletObjectId(walletId, WalletObjectData.Types.Tx, "abc"),
                new WalletObjectId(walletId, WalletObjectData.Types.Tx, "ABC")
            };
            await walletRepo.SetWalletObjectComment(ids, "initial comment");
            foreach (var id in ids)
                await walletRepo.AddOrUpdateWalletObjectData(id,
                    new WalletRepository.UpdateOperation.MergeObject(new JObject { ["other"] = "preserved" }));

            await using var ctx = tester.CreateContext();
            var conn = ctx.Database.GetDbConnection();
            await conn.ExecuteAsync("""
                CREATE FUNCTION fail_wallet_comment_update() RETURNS trigger AS $$
                BEGIN
                    IF NEW."Id" = 'abc' AND NEW."Data"->>'comment' = 'rejected comment' THEN
                        RAISE EXCEPTION 'comment update refused';
                    END IF;
                    RETURN NEW;
                END; $$ LANGUAGE plpgsql;
                CREATE TRIGGER fail_wallet_comment_update BEFORE UPDATE ON "WalletObjects"
                FOR EACH ROW EXECUTE FUNCTION fail_wallet_comment_update();
                """);
            await Assert.ThrowsAnyAsync<Exception>(() => walletRepo.SetWalletObjectComment(ids, "rejected comment"));
            foreach (var id in ids)
                Assert.Equal("initial comment", JsonParser.ParseObject((await walletRepo.GetWalletObject(id)).Data)["comment"].Value<string>());

            await Task.WhenAll(Enumerable.Range(0, 10).Select(i => walletRepo.SetWalletObjectComment(
                i % 2 == 0 ? ids : ids.Reverse().ToArray(), $"comment {i}")));
            var comments = await walletRepo.GetWalletTransactionsInfo(walletId, ids.Select(id => id.Id).ToArray());
            Assert.Equal(2, comments.Count);
            Assert.StartsWith("comment ", comments[ids[0].Id].Comment);
            Assert.Equal(comments[ids[0].Id].Comment, comments[ids[1].Id].Comment);

            await walletRepo.SetWalletObjectComment(ids, string.Empty);
            foreach (var id in ids)
            {
                var data = JsonParser.ParseObject((await walletRepo.GetWalletObject(id)).Data);
                Assert.Null(data["comment"]);
                Assert.Equal("preserved", data["other"].Value<string>());
            }
        }

        [Fact]
        public async Task MarkInvoiceStatusReportsFailures()
        {
            var tester = CreateDBTester();
            await tester.MigrateUntil();
            var events = tester.CreateEventAggregator();
            var invoiceRepository = tester.GetInvoiceRepository(events);
            await using var ctx = tester.CreateContext();
            var conn = ctx.Database.GetDbConnection();
            foreach (var (id, status) in new[] { ("New1", InvoiceStatus.New), ("Settled1", InvoiceStatus.Settled), ("Failing1", InvoiceStatus.New) })
            {
                var data = new BTCPayServer.Data.InvoiceData { Id = id, Created = DateTimeOffset.UtcNow, Status = status.ToString(), Currency = "USD" };
                data.SetBlob(new InvoiceEntity { Id = id, Currency = "USD", InvoiceTime = DateTimeOffset.UtcNow, Status = status });
                ctx.Invoices.Add(data);
            }
            await ctx.SaveChangesAsync();

            var published = new System.Collections.Generic.List<InvoiceEvent>();
            using var sub = events.Subscribe<InvoiceEvent>(e => published.Add(e));

            // Transition not allowed: reported as false, nothing published
            Assert.False(await invoiceRepository.MarkInvoiceStatus("Settled1", InvoiceStatus.Settled));
            Assert.Empty(published);

            // Allowed transition: true, published once
            Assert.True(await invoiceRepository.MarkInvoiceStatus("New1", InvoiceStatus.Settled));
            var completed = Assert.Single(published);
            Assert.Equal(InvoiceEvent.MarkedCompleted, completed.Name);
            Assert.Equal(InvoiceStatus.New, completed.PreviousStatus);
            published.Clear();

            Assert.True(await invoiceRepository.MarkInvoiceStatus("New1", InvoiceStatus.Invalid));
            var invalid = Assert.Single(published);
            Assert.Equal(InvoiceEvent.MarkedInvalid, invalid.Name);
            Assert.Equal(InvoiceStatus.Settled, invalid.PreviousStatus);
            published.Clear();

            // The save fails: the exception reaches the caller and no event is published
            await conn.ExecuteAsync("""
                CREATE FUNCTION fail_invoice_update() RETURNS trigger AS $$ BEGIN RAISE EXCEPTION 'update refused'; END; $$ LANGUAGE plpgsql;
                CREATE TRIGGER fail_invoice_update BEFORE UPDATE ON "Invoices" FOR EACH ROW EXECUTE FUNCTION fail_invoice_update();
                """);
            await Assert.ThrowsAnyAsync<Exception>(() => invoiceRepository.MarkInvoiceStatus("Failing1", InvoiceStatus.Settled));
            Assert.Empty(published);
        }

        [Fact]
        public async Task CanQueryMonitoredInvoices()
        {
            var tester = CreateDBTester();
            await tester.MigrateUntil();
            var invoiceRepository = tester.GetInvoiceRepository();
            await using var ctx = tester.CreateContext();
            var conn = ctx.Database.GetDbConnection();

            async Task AddPrompt(string invoiceId, string paymentMethodId, bool activated = true)
            {
                var prompt = new JObject();
                if (!activated)
                    prompt["inactive"] = true;
                prompt["currency"] = "USD";
                var query = """
                UPDATE "Invoices" SET "Blob2" = jsonb_set('{"prompts": {}}'::JSONB || COALESCE("Blob2",'{}'), ARRAY['prompts','@paymentMethodId'], '@prompt'::JSONB)
                WHERE "Id" = '@invoiceId'
                """;
                query = query.Replace("@paymentMethodId", paymentMethodId);
                query = query.Replace("@prompt", prompt.ToString());
                query = query.Replace("@invoiceId", invoiceId);
                Assert.Equal(1, await conn.ExecuteAsync(query));
            }

            await conn.ExecuteAsync("""
                INSERT INTO "Invoices" ("Id", "Created", "Status","Currency") VALUES
                ('BTCOnly', NOW(), 'New', 'USD'),
                ('LTCOnly', NOW(), 'New', 'USD'),
                ('LTCAndBTC', NOW(), 'New', 'USD'),
                ('LTCAndBTCLazy', NOW(), 'New', 'USD')
                """);
            foreach (var invoiceId in new[] { "LTCOnly", "LTCAndBTCLazy", "LTCAndBTC" })
            {
                await AddPrompt(invoiceId, "LTC-CHAIN");
            }
            foreach (var invoiceId in new[] { "BTCOnly", "LTCAndBTC" })
            {
                await AddPrompt(invoiceId, "BTC-CHAIN");
            }
            await AddPrompt("LTCAndBTCLazy", "BTC-CHAIN", false);

            var btc = PaymentMethodId.Parse("BTC-CHAIN");
            var ltc = PaymentMethodId.Parse("LTC-CHAIN");
            var invoices = await invoiceRepository.GetMonitoredInvoices(btc);
            Assert.Equal(2, invoices.Length);
            foreach (var invoiceId in new[] { "BTCOnly", "LTCAndBTC" })
            {
                Assert.Contains(invoices, i => i.Id == invoiceId);
            }
            invoices = await invoiceRepository.GetMonitoredInvoices(btc, true);
            Assert.Equal(3, invoices.Length);
            foreach (var invoiceId in new[] { "BTCOnly", "LTCAndBTC", "LTCAndBTCLazy" })
            {
                Assert.Contains(invoices, i => i.Id == invoiceId);
            }

            invoices = await invoiceRepository.GetMonitoredInvoices(ltc);
            Assert.Equal(3, invoices.Length);
            foreach (var invoiceId in new[] { "LTCAndBTC", "LTCAndBTC", "LTCAndBTCLazy" })
            {
                Assert.Contains(invoices, i => i.Id == invoiceId);
            }

            await conn.ExecuteAsync("""
                INSERT INTO "Payments" ("Id", "InvoiceDataId", "PaymentMethodId", "Status", "Blob2", "Created", "Amount", "Currency") VALUES
                ('1','LTCAndBTC', 'LTC-CHAIN', 'Processing', '{}'::JSONB, NOW(), 123, 'USD'),
                ('2','LTCAndBTC', 'BTC-CHAIN', 'Processing', '{}'::JSONB, NOW(), 123, 'USD'),
                ('3','LTCAndBTC', 'BTC-CHAIN', 'Processing', '{}'::JSONB, NOW(), 123, 'USD'),
                ('4','LTCAndBTC', 'BTC-CHAIN', 'Settled', '{}'::JSONB, NOW(), 123, 'USD');

                INSERT INTO "AddressInvoices" ("InvoiceDataId", "Address", "PaymentMethodId") VALUES
                ('LTCAndBTC', 'BTC1', 'BTC-CHAIN'),
                ('LTCAndBTC', 'BTC2', 'BTC-CHAIN'),
                ('LTCAndBTC', 'LTC1', 'LTC-CHAIN');
                """);

            var invoice = Assert.Single(await invoiceRepository.GetMonitoredInvoices(ltc), i => i.Id == "LTCAndBTC");
            var payment = Assert.Single(invoice.GetPayments(false));
            Assert.Equal("1", payment.Id);

            foreach (var includeNonActivated in new[] { true, false })
            {
                invoices = await invoiceRepository.GetMonitoredInvoices(btc, includeNonActivated);
                invoice = Assert.Single(invoices, i => i.Id == "LTCAndBTC");
                var payments = invoice.GetPayments(false);
                Assert.Equal(3, payments.Count);

                foreach (var paymentId in new[] { "2", "3", "4" })
                {
                    Assert.Contains(payments, p => p.Id == paymentId);
                }
                Assert.Equal(2, invoice.Addresses.Count);
                foreach (var addr in new[] { "BTC1", "BTC2" })
                {
                    Assert.Contains(invoice.Addresses, p => p.Address == addr);
                }
                if (!includeNonActivated)
                    Assert.DoesNotContain(invoices, i => i.Id == "LTCAndBTCLazy");
                else
                    Assert.Contains(invoices, i => i.Id == "LTCAndBTCLazy");
            }
        }

        [Fact]
        public async Task CanOnlyMarkMatchingPendingTransactionAsBroadcast()
        {
            var tester = CreateDBTester();
            await tester.MigrateUntil();
            const string storeId = "TestStore";

            await using (var ctx = tester.CreateContext())
            {
                await ctx.Database.GetDbConnection().ExecuteAsync("""
                    INSERT INTO "Stores" ("Id", "SpeedPolicy") VALUES (@storeId, 0);
                    """, new { storeId });
            }

            var networkProvider = CreateNetworkProvider();
            var network = networkProvider.GetNetwork<BTCPayNetwork>("BTC").NBitcoinNetwork;
            var service = new TestPendingTransactionService(
                networkProvider,
                tester.CreateContextFactory(),
                new EventAggregator(new BTCPayServer.Logging.Logs()),
                NullLogger<PendingTransactionService>.Instance);
            var requestBaseUrl = RequestBaseUrl.FromUrl("https://example.com");
            var p2shMultisig = CreateP2SHMultisigPendingTransaction(network, 1, Money.Satoshis(10_000));
            var psbtA = p2shMultisig.Psbt;
            var psbtB = CreatePendingTransactionPSBT(network, 2, Money.Satoshis(20_000));
            var pendingA = await service.CreatePendingTransaction(storeId, "BTC", psbtA, requestBaseUrl);
            var pendingB = await service.CreatePendingTransaction(storeId, "BTC", psbtB, requestBaseUrl);

            var noSignatureHash = psbtA.GetGlobalTransaction().GetHash();
            var finalTransactionHash = p2shMultisig.FinalTransaction.GetHash();
            Assert.Equal(noSignatureHash.ToString(), pendingA.NoSignatureTransactionId);
            Assert.Null(pendingA.TransactionId);
            Assert.NotEqual(noSignatureHash, finalTransactionHash);
            var finalTransactionWithoutSignatures = p2shMultisig.FinalTransaction.Clone();
            finalTransactionWithoutSignatures.RemoveSignatures();
            Assert.Equal(noSignatureHash, finalTransactionWithoutSignatures.GetHash());

            await service.Broadcasted(new PendingTransactionService.PendingTransactionFullId("BTC", storeId, pendingA.Id), psbtB.GetGlobalTransaction());

            await using (var ctx = tester.CreateContext())
            {
                var reloadedPendingA = await ctx.PendingTransactions.SingleAsync(p => p.Id == pendingA.Id);
                Assert.Equal(PendingTransactionState.Pending, reloadedPendingA.State);
            }

            await service.Broadcasted(new PendingTransactionService.PendingTransactionFullId("BTC", storeId, pendingA.Id), p2shMultisig.FinalTransaction);

            await using (var ctx = tester.CreateContext())
            {
                var reloadedPendingA = await ctx.PendingTransactions.SingleAsync(p => p.Id == pendingA.Id);
                var reloadedPendingB = await ctx.PendingTransactions.SingleAsync(p => p.Id == pendingB.Id);
                Assert.Equal(PendingTransactionState.Broadcast, reloadedPendingA.State);
                Assert.Equal(noSignatureHash.ToString(), reloadedPendingA.NoSignatureTransactionId);
                Assert.Equal(finalTransactionHash.ToString(), reloadedPendingA.TransactionId);
                Assert.NotEqual(reloadedPendingA.NoSignatureTransactionId, reloadedPendingA.TransactionId);
                Assert.Equal(PendingTransactionState.Pending, reloadedPendingB.State);
            }
        }

        [Fact]
        public async Task CanMatchPendingTransactionBroadcastEventByNoSignatureHash()
        {
            var tester = CreateDBTester();
            await tester.MigrateUntil();
            const string storeId = "TestStore";

            await using (var ctx = tester.CreateContext())
            {
                await ctx.Database.GetDbConnection().ExecuteAsync("""
                    INSERT INTO "Stores" ("Id", "SpeedPolicy") VALUES (@storeId, 0);
                    """, new { storeId });
            }

            var networkProvider = CreateNetworkProvider();
            var network = networkProvider.GetNetwork<BTCPayNetwork>("BTC").NBitcoinNetwork;
            var service = new TestPendingTransactionService(
                networkProvider,
                tester.CreateContextFactory(),
                new EventAggregator(new BTCPayServer.Logging.Logs()),
                NullLogger<PendingTransactionService>.Instance);
            var requestBaseUrl = RequestBaseUrl.FromUrl("https://example.com");
            var p2shMultisig = CreateP2SHMultisigPendingTransaction(network, 1, Money.Satoshis(10_000));
            var conflictingPsbt = CreatePendingTransactionPSBT(network, 1, Money.Satoshis(20_000));
            var matchingPending = await service.CreatePendingTransaction(storeId, "BTC", p2shMultisig.Psbt, requestBaseUrl);
            var conflictingPending = await service.CreatePendingTransaction(storeId, "BTC", conflictingPsbt, requestBaseUrl);

            await service.ProcessEventForTest(new NewOnChainTransactionEvent
            {
                PaymentMethodId = PaymentMethodId.Parse("BTC-CHAIN"),
                NewTransactionEvent = new NewTransactionEvent
                {
                    CryptoCode = "BTC",
                    TransactionData = new TransactionResult
                    {
                        Transaction = p2shMultisig.FinalTransaction,
                        TransactionHash = p2shMultisig.FinalTransaction.GetHash()
                    }
                }
            });

            await using (var ctx = tester.CreateContext())
            {
                var reloadedMatching = await ctx.PendingTransactions.SingleAsync(p => p.Id == matchingPending.Id);
                var reloadedConflict = await ctx.PendingTransactions.SingleAsync(p => p.Id == conflictingPending.Id);
                Assert.Equal(PendingTransactionState.Broadcast, reloadedMatching.State);
                Assert.Equal(p2shMultisig.FinalTransaction.GetHash().ToString(), reloadedMatching.TransactionId);
                Assert.Equal(PendingTransactionState.Invalidated, reloadedConflict.State);
                Assert.Null(reloadedConflict.TransactionId);
            }
        }

        private static (PSBT Psbt, Transaction FinalTransaction) CreateP2SHMultisigPendingTransaction(Network network, uint prevTxNonce, Money amount)
        {
            var keys = new[] { new Key(), new Key(), new Key() };
            var redeemScript = PayToMultiSigTemplate.Instance.GenerateScriptPubKey(2, keys.Select(key => key.PubKey).ToArray());
            var tx = Transaction.Create(network);
            tx.Version = 2;
            tx.LockTime = LockTime.Zero;
            tx.Inputs.Add(new TxIn(new OutPoint(uint256.Parse($"{prevTxNonce:x64}"), 0))
            {
                Sequence = Sequence.Final
            });
            tx.Outputs.Add(amount, new Key().GetScriptPubKey(ScriptPubKeyType.Legacy));
            var psbt = PSBT.FromTransaction(tx, network);
            psbt.Inputs[0].RedeemScript = redeemScript;

            var finalTransaction = tx.Clone();
            finalTransaction.Inputs[0].ScriptSig = new Script(
                Op.GetPushOp(new byte[] { 1, 2, 3 }),
                Op.GetPushOp(new byte[] { 4, 5, 6 }),
                Op.GetPushOp(redeemScript.ToBytes()));
            return (psbt, finalTransaction);
        }

        private static PSBT CreatePendingTransactionPSBT(Network network, uint prevTxNonce, Money amount)
        {
            var tx = Transaction.Create(network);
            tx.Version = 2;
            tx.LockTime = LockTime.Zero;
            tx.Inputs.Add(new TxIn(new OutPoint(uint256.Parse($"{prevTxNonce:x64}"), 0))
            {
                Sequence = Sequence.Final
            });
            tx.Outputs.Add(amount, new Key().GetScriptPubKey(ScriptPubKeyType.Legacy));
            return PSBT.FromTransaction(tx, network);
        }

        private class TestPendingTransactionService(
            BTCPayNetworkProvider networkProvider,
            ApplicationDbContextFactory dbContextFactory,
            EventAggregator eventAggregator,
            ILogger<PendingTransactionService> logger)
            : PendingTransactionService(networkProvider, dbContextFactory, eventAggregator, logger)
        {
            public Task ProcessEventForTest(object evt)
            {
                return base.ProcessEvent(evt, default);
            }
        }

        [Fact]
        public async Task CanMigrateApiKeys()
        {
            const string apiKey = "2683feeddb2277ce5f18e9ea2eb665aaec2bf700";
            const string permission = "btcpay.store.canviewstoresettings";
            const string permissionSuffix = "-btcpay.store.canviewstoresettings:Da7u4vBajRTAYg";
            const string expectedHash = "ac79f0e4b7e453b6417eed4a13af18338128272fe35f758f0fa82e51ab204f86";
            const string expectedApiKeyId = "akid_6f83c19078b05351";

            var tester = CreateDBTester();
            await tester.MigrateUntil("20260904133933_hardenapikey");
            await using (var ctx = tester.CreateContext())
            {
                await ctx.Database.GetDbConnection().ExecuteAsync("""
                    INSERT INTO "ApiKeys" ("Id", "Type", "Label", "Blob", "Blob2")
                    VALUES (@apiKey, 1, 'New', '\x'::bytea, CAST(@blob AS JSONB));

                    INSERT INTO "ApiKeyPermissionUsages" ("Id", "ApiKey", "Permission", "LastUsed", "UsageCount")
                    VALUES (@usageId, @apiKey, @permission, '2026-05-01 16:47:11.537205+00', 1);

                    INSERT INTO "ApiKeyPermissionUsages" ("Id", "ApiKey", "Permission", "LastUsed", "UsageCount")
                    VALUES ('orphan-permission', 'orphan-api-key', @permission, '2026-05-01 16:47:11.537205+00', 1);
                    """, new
                {
                    apiKey,
                    usageId = apiKey + permissionSuffix,
                    permission,
                    blob = "{\"permissions\":[\"btcpay.store.canviewstoresettings:Da7u4vBajRTAYg\"]}"
                });
            }

            await tester.CompleteMigrations();

            var selector = new APIKeyRepository.Selector.ByApiKey(apiKey);
            Assert.Equal(expectedHash, selector.GetHash());
            Assert.Equal(expectedApiKeyId, selector.GetId());

            await using (var ctx = tester.CreateContext())
            {
                var migratedApiKey = await ctx.ApiKeys.SingleAsync();
                Assert.Equal(expectedApiKeyId, migratedApiKey.Id);
                Assert.Equal(expectedHash, migratedApiKey.Hash);
                Assert.Equal("2683fe", migratedApiKey.Prefix);
                Assert.Null(migratedApiKey.Key);
                Assert.Null(migratedApiKey.CreatedAt);

                var usage = await ctx.ApiKeyPermissionUsages.SingleAsync();
                Assert.Equal(expectedApiKeyId, usage.ApiKeyId);
                Assert.Equal(expectedApiKeyId + permissionSuffix, usage.Id);
            }
        }

        [Fact]
        public async Task CanMigratePendingTransactionIds()
        {
            var tester = CreateDBTester();
            await tester.MigrateUntil("20260521120000_multi_sig");

            const string storeId = "TestStore";
            const string pendingTransactionId = "pending-transaction-id";
            const string noSignatureTransactionId = "no-signature-transaction-id";
            await using (var ctx = tester.CreateContext())
            {
                await ctx.Database.GetDbConnection().ExecuteAsync("""
                    INSERT INTO "Stores" ("Id", "SpeedPolicy") VALUES (@storeId, 0);
                    INSERT INTO "PendingTransactions" ("Id", "TransactionId", "CryptoCode", "StoreId", "State", "OutpointsUsed", "Blob2")
                    VALUES (@pendingTransactionId, @noSignatureTransactionId, 'BTC', @storeId, 0, ARRAY['prevout:0']::TEXT[], '{}'::JSONB);
                    """, new { storeId, pendingTransactionId, noSignatureTransactionId });
            }

            await tester.CompleteMigrations();

            await using (var ctx = tester.CreateContext())
            {
                var pendingTransaction = await ctx.PendingTransactions.SingleAsync(p => p.Id == pendingTransactionId);
                Assert.Equal(noSignatureTransactionId, pendingTransaction.NoSignatureTransactionId);
                Assert.Null(pendingTransaction.TransactionId);
            }
        }

    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

// Test purchases on a device: Apple's sandbox, or Google Play through Unity IAP 5 (not Amazon).
#if !UNITY_EDITOR && !TEAK_NOT_AVAILABLE && (UNITY_IOS || (UNITY_ANDROID && UNITY_PURCHASING_V5 && !AMAZON))
public partial class TestDriver {
    const string PurchaseEndpoint = "/me/purchase";

#if UNITY_IOS
// Sandbox purchases. Each asks the runner for "purchase-sheet": the driver confirms the system sheet,
// but only one that shows it's a sandbox purchase on the sandbox account (SandboxSheet.swift).
//
//   SK1: bought through SKPaymentQueue directly (SK1Purchase.m). Teak's own observer has to send it
//        to /me/purchase with no call from the game, and get a reply.
//   SK2: bought through Unity IAP 5, which hands the transaction to ReportStoreKit2Transaction
//        (TestDriver.cs). Teak has to send it, with its JWS, and get a reply. IAP 5 builds only.
//        Unity IAP 5 can re-deliver SK1's transaction, which Teak then reports with a JWS too, so the
//        send has to be for a transaction no earlier test reported.
    [DllImport("__Internal")]
    private static extern void TeakCleanroomSK1Purchase(string productId);

    IEnumerable<Test> PurchaseTests() {
        yield return TestBuilder.Build("SK1 Purchase Posts", this)
            .AskRunner("purchase-sheet")
            .Timeout(240)
            .WhenStarted((Action<Test.TestState> state) => {
                UnityEngine.Debug.Log("[Test Driver] SK1 purchase of " + this.testPurchaseAppleSku);
                TeakCleanroomSK1Purchase(this.testPurchaseAppleSku);
                state(Test.TestState.Passed);
            })
            .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                // Teak's SKPaymentObserver logs transaction.purchased before it builds the request;
                // the request it sends carries no JWS, which is how it differs from an SK2 report.
                if ("transaction.purchased".Equals(logEvent.EventType)) {
                    this.testContext["sk1Seen"] = true;
                } else if ("transaction.canceled".Equals(logEvent.EventType)) {
                    // The driver cancels a sign-in prompt it can't answer.
                    this.FailCurrentTest("the purchase was canceled");
                    return;
                }
                state(this.PurchaseReplied(logEvent, this.IsSK1Send) ? Test.TestState.Passed : Test.TestState.Pending);
            })
            .BeforeFinished((Action<Test.TestState> state) => {
                state(this.testContext.ContainsKey("sk1Seen") ? Test.TestState.Passed : Test.TestState.Failed);
            });

#if UNITY_PURCHASING_V5
        yield return TestBuilder.Build("SK2 Purchase Reported", this)
            .AskRunner("purchase-sheet")
            .Timeout(240)
            .WhenStarted((Action<Test.TestState> state) => {
                if (!this.TryStartTestPurchase(this.testPurchaseSku)) {
                    this.FailCurrentTest("Unity IAP hasn't fetched " + this.testPurchaseSku);
                    return;
                }
                this.testContext["purchaseStarted"] = true;
                state(Test.TestState.Passed);
            })
            .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                if ("purchase.report_storekit2".Equals(logEvent.EventType)) {
                    this.testContext["sk2Reported"] = true;
                }
                state(this.PurchaseReplied(logEvent, this.IsSK2Send) ? Test.TestState.Passed : Test.TestState.Pending);
            })
            .BeforeFinished((Action<Test.TestState> state) => {
                state(this.testContext.ContainsKey("sk2Reported") ? Test.TestState.Passed : Test.TestState.Failed);
            });
#endif
    }

    // An SK2 report carries the transaction's JWS and an SK1 one doesn't, which is how they differ.
    bool IsAppleSend(Dictionary<string, object> payload, bool storeKit2) {
        return payload.ContainsKey("jws_representation") == storeKit2 && this.testPurchaseAppleSku.Equals(payload.GetValueOrDefault("product_id"));
    }

    // Transactions an earlier purchase test reported, for the whole run. Kept in memory only: SK1 and
    // SK2 run back to back with no relaunch between them.
    HashSet<string> ReportedAppleTransactions {
        get {
            HashSet<string> ids = this.globalContext.GetValueOrDefault("reportedAppleTransactions") as HashSet<string>;
            if (ids == null) {
                ids = new HashSet<string>();
                this.globalContext["reportedAppleTransactions"] = ids;
            }
            return ids;
        }
    }

    // The JSON reader may hand the id back as a number, so compare it as text.
    static string TransactionId(Dictionary<string, object> payload) {
        object id = payload.GetValueOrDefault("transaction_identifier");
        return id == null ? null : Convert.ToString(id, CultureInfo.InvariantCulture);
    }

    bool IsSK1Send(Dictionary<string, object> payload) {
        if (!this.IsAppleSend(payload, false)) {
            return false;
        }
        string transaction = TransactionId(payload);
        if (transaction != null) {
            this.ReportedAppleTransactions.Add(transaction);
        }
        return true;
    }

    // A report of a transaction an earlier test made isn't this test's purchase; keep waiting for one.
    bool IsSK2Send(Dictionary<string, object> payload) {
        if (!this.IsAppleSend(payload, true)) {
            return false;
        }
        string transaction = TransactionId(payload);
        if (transaction != null && this.ReportedAppleTransactions.Contains(transaction)) {
            UnityEngine.Debug.Log("[Test Driver] SK2 report of " + transaction + " is an earlier test's transaction, not this test's");
            return false;
        }
        return true;
    }
#else
    // Google Play, bought through Unity IAP 5 on a license tester's test card; the runner confirms
    // Play's sheet ("purchase-sheet"). Teak's own BillingClient sees the purchase and sends it to
    // /me/purchase with no call from the game. carrot tracks it only when the send has all of
    // CarrotPurchaseKeys, and replies 200 either way, so the test checks the keys as well.
    //
    // Only in the dev Google Play build: Play sells only to this package.
    const string PlayAppId = "io.teak.sdk.unity.dev";
    static readonly string[] CarrotPurchaseKeys = { "purchase_token", "product_id", "price_amount_micros", "price_currency_code" };

    IEnumerable<Test> PurchaseTests() {
        if (!PlayAppId.Equals(UnityEngine.Application.identifier)) {
            yield break;
        }

        yield return TestBuilder.Build("Play Purchase Reported", this)
            .AskRunner("purchase-sheet")
            .Timeout(240)
            .WhenStarted((Action<Test.TestState> state) => {
                if (!this.TryStartTestPurchase(this.testPurchaseSku)) {
                    this.FailCurrentTest("Unity IAP hasn't fetched " + this.testPurchaseSku);
                    return;
                }
                this.testContext["purchaseStarted"] = true;
                state(Test.TestState.Passed);
            })
            .ExpectLogEvent((TeakLogEvent logEvent, Action<Test.TestState> state) => {
                state(this.PurchaseReplied(logEvent, this.IsPlaySend) ? Test.TestState.Passed : Test.TestState.Pending);
            });
    }

    // This test's send is for the test product, after the test started the purchase. Another product's
    // is an older order being reported. One missing a key the server needs fails the test.
    bool IsPlaySend(Dictionary<string, object> payload) {
        object product = payload.GetValueOrDefault("product_id");
        if (!this.testContext.ContainsKey("purchaseStarted") || (product != null && !this.testPurchaseSku.Equals(product))) {
            return false;
        }
        string missing = CarrotPurchaseKeys.FirstOrDefault(key => !payload.ContainsKey(key));
        if (missing != null) {
            this.FailCurrentTest("the /me/purchase send has no " + missing + ", so the server won't track it");
            return false;
        }
        return true;
    }
#endif

    // From Unity IAP's OnPurchaseFailed: a canceled or failed purchase ends a Unity IAP purchase test now.
    void OnTestPurchaseFailed(string reason) {
        if (this.testContext.ContainsKey("purchaseStarted")) {
            this.FailCurrentTest("Unity IAP purchase failed: " + reason);
        }
    }

    // True on the reply to this test's /me/purchase. isTestsSend picks the send from its payload; the
    // reply is the one with the same request id.
    bool PurchaseReplied(TeakLogEvent logEvent, Func<Dictionary<string, object>, bool> isTestsSend) {
        Dictionary<string, object> payload = RequestPayload(logEvent, PurchaseEndpoint);
        if (payload != null) {
            UnityEngine.Debug.Log("[Test Driver] purchase send " + payload.GetValueOrDefault("product_id") +
                                  " jws=" + payload.ContainsKey("jws_representation") +
                                  " transaction " + (payload.GetValueOrDefault("transaction_identifier") ?? payload.GetValueOrDefault("order_id")));
            if (isTestsSend(payload)) {
                this.testContext["purchaseRequestId"] = logEvent.EventData.GetValueOrDefault("request_id");
            }
            return false;
        }
        object requestId = this.testContext.GetValueOrDefault("purchaseRequestId");
        if ("request.reply".Equals(logEvent.EventType) && requestId != null && logEvent.EventData != null &&
            requestId.Equals(logEvent.EventData.GetValueOrDefault("request_id"))) {
            UnityEngine.Debug.Log("[Test Driver] purchase reply " + MiniJSON.Teak.Json.Serialize(logEvent.EventData.GetValueOrDefault("payload")));
            return true;
        }
        return false;
    }
}
#endif

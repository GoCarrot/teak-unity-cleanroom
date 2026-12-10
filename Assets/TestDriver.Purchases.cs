using System;
using System.Collections.Generic;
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
                state(this.PurchaseReplied(logEvent, false) ? Test.TestState.Passed : Test.TestState.Pending);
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
                state(this.PurchaseReplied(logEvent, true) ? Test.TestState.Passed : Test.TestState.Pending);
            })
            .BeforeFinished((Action<Test.TestState> state) => {
                state(this.testContext.ContainsKey("sk2Reported") ? Test.TestState.Passed : Test.TestState.Failed);
            });
#endif
    }
#else
    // Google Play, bought through Unity IAP 5 on a license tester's test card; the runner confirms
    // Play's sheet ("purchase-sheet"). Teak's own BillingClient sees the purchase and sends it to
    // /me/purchase with no call from the game. carrot tracks it only when the send has all of
    // CarrotPurchaseKeys, and replies 200 either way, so the test checks the keys as well.
    //
    // Only in the Play app (PLAY_APP=true): Play sells only to that package.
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
                Dictionary<string, object> payload = RequestPayload(logEvent, PurchaseEndpoint);
                if (payload != null && this.testContext.ContainsKey("purchaseStarted")) {
                    object product = payload.GetValueOrDefault("product_id");
                    UnityEngine.Debug.Log("[Test Driver] purchase send " + product + " order " + payload.GetValueOrDefault("order_id"));
                    // Another product's send is an older order being reported, not this one.
                    if (product != null && !this.testPurchaseSku.Equals(product)) {
                        return;
                    }
                    string missing = CarrotPurchaseKeys.FirstOrDefault(key => !payload.ContainsKey(key));
                    if (missing != null) {
                        this.FailCurrentTest("the /me/purchase send has no " + missing + ", so the server won't track it");
                        return;
                    }
                    this.testContext["purchaseRequestId"] = logEvent.EventData.GetValueOrDefault("request_id");
                    return;
                }
                state(this.PurchaseReplyLanded(logEvent) ? Test.TestState.Passed : Test.TestState.Pending);
            });
    }
#endif

    // From Unity IAP's OnPurchaseFailed: a canceled or failed purchase ends a Unity IAP purchase test now.
    void OnTestPurchaseFailed(string reason) {
        if (this.testContext.ContainsKey("purchaseStarted")) {
            this.FailCurrentTest("Unity IAP purchase failed: " + reason);
        }
    }

#if UNITY_IOS
    // True on the reply to this test's /me/purchase: the send for the test product, with a JWS for an
    // SK2 report and without one for SK1, then the reply with the same request id.
    bool PurchaseReplied(TeakLogEvent logEvent, bool storeKit2) {
        Dictionary<string, object> payload = RequestPayload(logEvent, PurchaseEndpoint);
        if (payload != null) {
            bool hasJws = payload.ContainsKey("jws_representation");
            object product = payload.GetValueOrDefault("product_id");
            UnityEngine.Debug.Log("[Test Driver] purchase send " + product + " jws=" + hasJws + " transaction " + payload.GetValueOrDefault("transaction_identifier"));
            if (hasJws == storeKit2 && this.testPurchaseAppleSku.Equals(product)) {
                this.testContext["purchaseRequestId"] = logEvent.EventData.GetValueOrDefault("request_id");
            }
            return false;
        }
        return this.PurchaseReplyLanded(logEvent);
    }
#endif

    // True on the reply to the /me/purchase send the test picked, by its request id.
    bool PurchaseReplyLanded(TeakLogEvent logEvent) {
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

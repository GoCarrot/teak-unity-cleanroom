#import <StoreKit/StoreKit.h>

// A StoreKit 1 purchase made straight through SKPaymentQueue, the way a game that doesn't use Unity
// IAP would. Teak's own transaction observer has to see it and report it with no call from the game.
// This finishes the transaction once it's done, which Teak never does.
//
//   [Test Driver] sk1 purchase <state> <product> <transaction id or error>

@interface TeakCleanroomSK1Purchase : NSObject <SKProductsRequestDelegate, SKPaymentTransactionObserver>
@property (strong, nonatomic) SKProductsRequest* request;
@end

static TeakCleanroomSK1Purchase* purchase;

static void LogPurchase(NSString* state, NSString* product, NSString* detail) {
  NSLog(@"[Test Driver] sk1 purchase %@ %@ %@", state, product, detail ?: @"");
}

@implementation TeakCleanroomSK1Purchase

- (void)start:(NSString*)productId {
  [[SKPaymentQueue defaultQueue] addTransactionObserver:self];
  self.request = [[SKProductsRequest alloc] initWithProductIdentifiers:[NSSet setWithObject:productId]];
  self.request.delegate = self;
  [self.request start];
}

- (void)productsRequest:(SKProductsRequest*)request didReceiveResponse:(SKProductsResponse*)response {
  SKProduct* product = response.products.firstObject;
  if (product == nil) {
    LogPurchase(@"failed", [response.invalidProductIdentifiers componentsJoinedByString:@","], @"no such product");
    return;
  }
  LogPurchase(@"started", product.productIdentifier, nil);
  [[SKPaymentQueue defaultQueue] addPayment:[SKPayment paymentWithProduct:product]];
}

- (void)request:(SKRequest*)request didFailWithError:(NSError*)error {
  LogPurchase(@"failed", @"(product request)", error.localizedDescription);
}

- (void)paymentQueue:(SKPaymentQueue*)queue updatedTransactions:(NSArray<SKPaymentTransaction*>*)transactions {
  for (SKPaymentTransaction* transaction in transactions) {
    NSString* product = transaction.payment.productIdentifier;
    switch (transaction.transactionState) {
      case SKPaymentTransactionStatePurchased:
        LogPurchase(@"purchased", product, transaction.transactionIdentifier);
        [queue finishTransaction:transaction];
        break;
      case SKPaymentTransactionStateFailed:
        LogPurchase(@"failed", product, transaction.error.localizedDescription);
        [queue finishTransaction:transaction];
        break;
      default:
        break;
    }
  }
}

@end

void TeakCleanroomSK1Purchase(const char* productId) {
  if (purchase == nil) {
    purchase = [[TeakCleanroomSK1Purchase alloc] init];
  }
  [purchase start:[NSString stringWithUTF8String:productId]];
}

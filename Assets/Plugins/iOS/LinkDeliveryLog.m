#import <UIKit/UIKit.h>
#import <objc/runtime.h>
#import <os/log.h>

// Logs which UIKit callback delivered a link (NSUserActivity for a universal link, UIOpenURLContext
// for a custom scheme), which Unity's single open-URL notification hides. Each hook calls the
// original.
//
//   [Test Driver] link delivery path=<callback> type=<activity type | url-context> url=<url>
//
// Teak's own log lines show as <private> in the device log, so some of its events are repeated here.
// This runs in Teak's native log listener, so it logs while Unity is paused.
//
//   [Test Driver] teak event request.send users.json launch_link=<url | (none)>
//   [Test Driver] teak event deep_link.<name> <message or event data as JSON>
//
// and in a device run (launched with TEAK_CLEANROOM_DEVICE_RUN):
//
//   [Test Driver] teak event request.<name> /me/profile id=<request_id> <fields>
//   [Test Driver] teak event session.state <old> -> <new>

static void LogDelivery(NSString* path, NSString* type, NSURL* url) {
    os_log(OS_LOG_DEFAULT, "[Test Driver] link delivery path=%{public}@ type=%{public}@ url=%{public}@", path, type, url.absoluteString);
}

// event_data as one line: a string as is, a dictionary as JSON.
static NSString* OneLine(id data) {
    if (![NSJSONSerialization isValidJSONObject:data]) return [data description];
    NSData* json = [NSJSONSerialization dataWithJSONObject:data options:0 error:nil];
    return json ? [[NSString alloc] initWithData:json encoding:NSUTF8StringEncoding] : [data description];
}

static BOOL IsDeviceRun(void) {
    return NSProcessInfo.processInfo.environment[@"TEAK_CLEANROOM_DEVICE_RUN"] != nil;
}

// The request events a device run reads: what was sent, what came back, and each retry.
static void LogRequestEvent(NSString* event, NSDictionary* data) {
    NSString* endpoint = data[@"endpoint"];
    if (![endpoint isEqualToString:@"/me/profile"]) return;

    NSDictionary* body = [data[@"payload"] isKindOfClass:[NSDictionary class]] ? data[@"payload"] : @{};
    NSMutableDictionary* fields = [NSMutableDictionary dictionary];
    if ([event isEqualToString:@"request.send"]) {
        fields[@"number_attributes"] = body[@"number_attributes"];
        fields[@"profile_seq"] = body[@"profile_seq"];
    } else if ([event isEqualToString:@"request.reply"]) {
        fields[@"status"] = body[@"status"];
        fields[@"response_time"] = data[@"response_time"];
    } else {
        fields[@"status"] = data[@"status"];
        fields[@"error_domain"] = data[@"error_domain"];
        fields[@"error_code"] = data[@"error_code"];
    }
    os_log(OS_LOG_DEFAULT, "[Test Driver] teak event %{public}@ %{public}@ id=%{public}@ %{public}@",
           event, endpoint, data[@"request_id"], OneLine(fields));
}

static void LogTeakEvent(NSString* event, NSDictionary* payload) {
    id data = payload[@"event_data"];
    if (IsDeviceRun() && [data isKindOfClass:[NSDictionary class]]) {
        if ([event hasPrefix:@"request."]) {
            LogRequestEvent(event, data);
        } else if ([event isEqualToString:@"session.state"]) {
            os_log(OS_LOG_DEFAULT, "[Test Driver] teak event session.state %{public}@ -> %{public}@", data[@"old_state"], data[@"state"]);
        }
    }
    if ([event isEqualToString:@"request.send"] && [data isKindOfClass:[NSDictionary class]]) {
        if ([data[@"endpoint"] hasSuffix:@"/users.json"] && [data[@"payload"] isKindOfClass:[NSDictionary class]]) {
            id launchLink = data[@"payload"][@"launch_link"];
            os_log(OS_LOG_DEFAULT, "[Test Driver] teak event request.send users.json launch_link=%{public}@", launchLink ?: @"(none)");
        }
    } else if ([event hasPrefix:@"deep_link."]) {
        id message = [data isKindOfClass:[NSDictionary class]] && data[@"message"] != nil ? data[@"message"] : data;
        os_log(OS_LOG_DEFAULT, "[Test Driver] teak event %{public}@ %{public}@", event, OneLine(message));
    }
}

// Puts LogTeakEvent in front of Teak's log listener, which Unity's bridge installs in a constructor.
// Installed when launching finishes: that is after Unity's constructor has set the listener and before
// any scene connects, and on a cold start Teak sends its deep_link request while it handles the link.
static void WrapTeakLogListener(void) {
    Class teakClass = NSClassFromString(@"Teak");
    id teak = [teakClass respondsToSelector:@selector(sharedInstance)] ? [teakClass performSelector:@selector(sharedInstance)] : nil;
    if (teak == nil) return;
    void (^original)(NSString*, NSString*, NSDictionary*) = [teak valueForKey:@"logListener"];
    [teak setValue:^(NSString* event, NSString* level, NSDictionary* payload) {
        LogTeakEvent(event, payload);
        if (original != nil) original(event, level, payload);
    } forKey:@"logListener"];
    os_log(OS_LOG_DEFAULT, "[Test Driver] teak log listener wrapped, had one: %{public}@", original != nil ? @"yes" : @"no");
}

static void LogActivity(NSString* path, NSUserActivity* activity) {
    LogDelivery(path, activity.activityType, activity.webpageURL);
}

static void LogContext(NSString* path, UIOpenURLContext* context) API_AVAILABLE(ios(13.0));
static void LogContext(NSString* path, UIOpenURLContext* context) {
    LogDelivery(path, @"url-context", context.URL);
}

// Swaps in hook for klass's sel and stores the IMP it replaced. NO if klass doesn't implement sel.
static BOOL Hook(Class klass, SEL sel, IMP hook, IMP* original) {
    Method method = klass ? class_getInstanceMethod(klass, sel) : NULL;
    if (method == NULL) return NO;
    *original = method_setImplementation(method, hook);
    return YES;
}

static void (*sSceneConnect)(id, SEL, UIScene*, UISceneSession*, UISceneConnectionOptions*);
static void (*sSceneActivity)(id, SEL, UIScene*, NSUserActivity*);
static void (*sSceneOpenContexts)(id, SEL, UIScene*, NSSet<UIOpenURLContext*>*);
static BOOL (*sAppActivity)(id, SEL, UIApplication*, NSUserActivity*, id);
static BOOL (*sAppOpenURL)(id, SEL, UIApplication*, NSURL*, NSDictionary*);

API_AVAILABLE(ios(13.0))
static void SceneConnect(id self, SEL cmd, UIScene* scene, UISceneSession* session, UISceneConnectionOptions* options) {
    for (NSUserActivity* activity in options.userActivities) LogActivity(@"scene:willConnectToSession:options:", activity);
    for (UIOpenURLContext* context in options.URLContexts) LogContext(@"scene:willConnectToSession:options:", context);
    sSceneConnect(self, cmd, scene, session, options);
}

static void SceneActivity(id self, SEL cmd, UIScene* scene, NSUserActivity* activity) {
    LogActivity(@"scene:continueUserActivity:", activity);
    sSceneActivity(self, cmd, scene, activity);
}

API_AVAILABLE(ios(13.0))
static void SceneOpenContexts(id self, SEL cmd, UIScene* scene, NSSet<UIOpenURLContext*>* contexts) {
    for (UIOpenURLContext* context in contexts) LogContext(@"scene:openURLContexts:", context);
    sSceneOpenContexts(self, cmd, scene, contexts);
}

static BOOL AppActivity(id self, SEL cmd, UIApplication* application, NSUserActivity* activity, id handler) {
    LogActivity(@"application:continueUserActivity:restorationHandler:", activity);
    return sAppActivity(self, cmd, application, activity, handler);
}

static BOOL AppOpenURL(id self, SEL cmd, UIApplication* application, NSURL* url, NSDictionary* options) {
    LogDelivery(@"application:openURL:options:", @"url", url);
    return sAppOpenURL(self, cmd, application, url, options);
}

API_AVAILABLE(ios(13.0))
static BOOL HookScene(Class klass) {
    BOOL hooked = NO;
    hooked |= Hook(klass, @selector(scene:willConnectToSession:options:), (IMP)SceneConnect, (IMP*)&sSceneConnect);
    hooked |= Hook(klass, @selector(scene:continueUserActivity:), (IMP)SceneActivity, (IMP*)&sSceneActivity);
    hooked |= Hook(klass, @selector(scene:openURLContexts:), (IMP)SceneOpenContexts, (IMP*)&sSceneOpenContexts);
    return hooked;
}

// The legacy (app delegate) lifecycle.
static BOOL HookAppDelegate(Class klass) {
    BOOL hooked = NO;
    hooked |= Hook(klass, @selector(application:continueUserActivity:restorationHandler:), (IMP)AppActivity, (IMP*)&sAppActivity);
    hooked |= Hook(klass, @selector(application:openURL:options:), (IMP)AppOpenURL, (IMP*)&sAppOpenURL);
    return hooked;
}

@interface TeakCleanroomLinkDeliveryLog : NSObject
@end

@implementation TeakCleanroomLinkDeliveryLog

+ (void)load {
    BOOL scene = NO;
    if (@available(iOS 13.0, *)) {
        scene = HookScene(NSClassFromString(@"UnityScene"));
    }
    BOOL appDelegate = HookAppDelegate(NSClassFromString(@"UnityAppController"));
    NSLog(@"[Test Driver] link delivery hooks: UnityScene=%@ UnityAppController=%@", scene ? @"yes" : @"no", appDelegate ? @"yes" : @"no");
    [[NSNotificationCenter defaultCenter] addObserverForName:UIApplicationDidFinishLaunchingNotification
                                                      object:nil
                                                       queue:nil
                                                  usingBlock:^(NSNotification* note) { WrapTeakLogListener(); }];
}

@end

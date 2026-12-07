#import <UIKit/UIKit.h>
#import <objc/message.h>
#import <objc/runtime.h>
#import <os/log.h>

// The native half of a device run (Assets/TestDriver.DeviceRun.cs).
//
// In a device run (launched with TEAK_CLEANROOM_DEVICE_RUN), logs the background tasks Teak holds,
// which show whether the app is kept awake for a send:
//
//   [Test Driver] background task begin <name> id=<n>
//   [Test Driver] background task end id=<n>

static NSMutableSet<NSNumber*>* TeakTasks(void) {
    static NSMutableSet<NSNumber*>* tasks;
    static dispatch_once_t once;
    dispatch_once(&once, ^{ tasks = [NSMutableSet set]; });
    return tasks;
}

static UIBackgroundTaskIdentifier (*sBeginTask)(id, SEL, NSString*, dispatch_block_t);
static void (*sEndTask)(id, SEL, UIBackgroundTaskIdentifier);

static UIBackgroundTaskIdentifier BeginTask(id self, SEL cmd, NSString* name, dispatch_block_t expiration) {
    UIBackgroundTaskIdentifier task = sBeginTask(self, cmd, name, expiration);
    if ([name hasPrefix:@"io.teak.sdk."]) {
        @synchronized(TeakTasks()) { [TeakTasks() addObject:@(task)]; }
        os_log(OS_LOG_DEFAULT, "[Test Driver] background task begin %{public}@ id=%lu", name, (unsigned long)task);
    }
    return task;
}

static void EndTask(id self, SEL cmd, UIBackgroundTaskIdentifier task) {
    BOOL teak;
    @synchronized(TeakTasks()) {
        teak = [TeakTasks() containsObject:@(task)];
        [TeakTasks() removeObject:@(task)];
    }
    if (teak) os_log(OS_LOG_DEFAULT, "[Test Driver] background task end id=%lu", (unsigned long)task);
    sEndTask(self, cmd, task);
}

// Sets a Teak number attribute once the app is in the background, as a game saving its state there
// would. Unity is paused by then, so C# can't do it.
void TeakCleanroomSetOnBackground(const char* key, double value) {
    NSString* attribute = [NSString stringWithUTF8String:key];
    __block id observer = [[NSNotificationCenter defaultCenter]
        addObserverForName:UIApplicationDidEnterBackgroundNotification
                    object:nil
                     queue:nil
                usingBlock:^(NSNotification* note) {
                    [[NSNotificationCenter defaultCenter] removeObserver:observer];
                    os_log(OS_LOG_DEFAULT, "[Device Run] set %{public}@=%lld", attribute, (long long)value);
                    id teak = [NSClassFromString(@"Teak") performSelector:@selector(sharedInstance)];
                    ((void (*)(id, SEL, double, NSString*))objc_msgSend)(teak, NSSelectorFromString(@"setNumericAttribute:forKey:"), value, attribute);
                }];
}

@interface TeakCleanroomDeviceRun : NSObject
@end

@implementation TeakCleanroomDeviceRun

+ (void)load {
    if (NSProcessInfo.processInfo.environment[@"TEAK_CLEANROOM_DEVICE_RUN"] == nil) return;

    Method begin = class_getInstanceMethod([UIApplication class], @selector(beginBackgroundTaskWithName:expirationHandler:));
    Method end = class_getInstanceMethod([UIApplication class], @selector(endBackgroundTask:));
    sBeginTask = (void*)method_setImplementation(begin, (IMP)BeginTask);
    sEndTask = (void*)method_setImplementation(end, (IMP)EndTask);
}

@end

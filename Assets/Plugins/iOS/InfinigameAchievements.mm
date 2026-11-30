#import <GameKit/GameKit.h>
#import <TargetConditionals.h>
#if TARGET_OS_OSX
#import <AppKit/AppKit.h>
#import <Security/Security.h>
#else
#import <UIKit/UIKit.h>
extern "C" UIViewController *UnityGetGLViewController(void);
#endif

// Unity calls these entry points on the main thread. GameKit completions return to it before updating state.
static NSString *owner = @"";
static NSMutableDictionary<NSString *, NSNumber *> *progress;
static bool changed, loading, submitting;
static NSUInteger generation;
static double retryLoad;

static NSString *playerID() {
    GKLocalPlayer *player = GKLocalPlayer.localPlayer;
    return player.isAuthenticated ? player.gamePlayerID : @"";
}

extern "C" bool InfinigameAchievementsStart(void) {
#if TARGET_OS_OSX
    SecTaskRef task = SecTaskCreateFromSelf(NULL);
    if (!task) return false;
    NSNumber *entitled = CFBridgingRelease(SecTaskCopyValueForEntitlement(task, CFSTR("com.apple.developer.game-center"), NULL));
    CFRelease(task);
    if (!entitled.boolValue) return false;
#endif
    changed = true;
    GKLocalPlayer.localPlayer.authenticateHandler = ^(id controller, NSError *error) {
        if (!controller) return;
        dispatch_async(dispatch_get_main_queue(), ^{
#if TARGET_OS_OSX
            [NSApp.mainWindow.contentViewController presentViewControllerAsSheet:controller];
#else
            [UnityGetGLViewController() presentViewController:controller animated:YES completion:nil];
#endif
        });
    };
    return true;
}

// Only allocate a snapshot when the account or its acknowledged percentages have changed.
extern "C" char *InfinigameAchievementsPoll(void) {
    NSString *current = playerID();
    if (![owner isEqualToString:current]) {
        owner = [current copy]; generation++;
        loading = submitting = false; progress = nil; changed = true; retryLoad = 0;
    }
    if (owner.length && !progress && !loading && NSProcessInfo.processInfo.systemUptime >= retryLoad) {
        loading = true;
        NSUInteger request = generation;
        [GKAchievement loadAchievementsWithCompletionHandler:^(NSArray<GKAchievement *> *records, NSError *error) {
            dispatch_async(dispatch_get_main_queue(), ^{
                if (request != generation) return;
                loading = false;
                if (error) { retryLoad = NSProcessInfo.processInfo.systemUptime + 30; return; }
                progress = [NSMutableDictionary dictionary];
                for (GKAchievement *a in records) progress[a.identifier] = @(a.percentComplete);
                changed = true;
            });
        }];
    }
    if (!changed) return NULL;
    changed = false;
    NSMutableArray *entries = [NSMutableArray array];
    for (NSString *key in progress) [entries addObject:@{@"id": key, @"percent": progress[key]}];
    NSData *data = [NSJSONSerialization dataWithJSONObject:@{@"owner": owner, @"ready": @(progress != nil), @"entries": entries} options:0 error:nil];
    return data ? strndup((const char *)data.bytes, data.length) : NULL;
}

extern "C" void InfinigameAchievementsReport(const char *expected, const char *json) {
    if (!progress || submitting || !expected || !json || ![owner isEqualToString:@(expected)] || ![owner isEqualToString:playerID()]) return;
    NSData *data = [NSData dataWithBytes:json length:strlen(json)];
    NSDictionary *batch = [NSJSONSerialization JSONObjectWithData:data options:0 error:nil];
    NSMutableArray<GKAchievement *> *reports = [NSMutableArray array];
    for (NSDictionary *entry in batch[@"entries"]) {
        NSString *key = entry[@"id"];
        double value = [entry[@"percent"] doubleValue];
        if (value <= [progress[key] doubleValue]) continue;
        GKAchievement *a = [[GKAchievement alloc] initWithIdentifier:key];
        a.percentComplete = value;
        a.showsCompletionBanner = NO; // The game presents one notice on every platform.
        [reports addObject:a];
    }
    if (!reports.count) return;
    submitting = true;
    NSUInteger request = generation;
    [GKAchievement reportAchievements:reports withCompletionHandler:^(NSError *error) {
        dispatch_async(dispatch_get_main_queue(), ^{
            if (request != generation) return;
            submitting = false;
            if (error) return;
            for (GKAchievement *a in reports) progress[a.identifier] = @(a.percentComplete);
            changed = true;
        });
    }];
}

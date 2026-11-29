#import <CloudKit/CloudKit.h>
#import <Security/Security.h>
#import <TargetConditionals.h>
#import <stdatomic.h>

static atomic_uint accountGeneration;
static NSString *const ContainerID = @"iCloud.com.mikemcquaid.Infinigame";

// Ad hoc Mac builds have no iCloud entitlement. Creating a CKContainer there can terminate the app.
extern "C" bool InfinigameCloudAvailable(void) {
#if TARGET_OS_OSX
    SecTaskRef task = SecTaskCreateFromSelf(NULL);
    if (!task) return false;
    NSArray *containers = CFBridgingRelease(SecTaskCopyValueForEntitlement(task, CFSTR("com.apple.developer.icloud-container-identifiers"), NULL));
    CFRelease(task);
    return [containers containsObject:ContainerID];
#else
    return true;
#endif
}

// Called only on a managed worker. All callback state is heap-owned if a request times out.
extern "C" char *InfinigameCloudExchange(int slot, const char *expectedAccount, const char *expectedTag, const char *save) {
    @autoreleasepool {
        if (slot < 0 || slot >= 3 || !InfinigameCloudAvailable()) return NULL;
        static dispatch_once_t observe;
        dispatch_once(&observe, ^{
            [NSNotificationCenter.defaultCenter addObserverForName:CKAccountChangedNotification object:nil queue:nil usingBlock:^(NSNotification *note) {
                atomic_fetch_add(&accountGeneration, 1);
            }];
        });
        unsigned int generation = atomic_load(&accountGeneration);
        CKContainer *container = [CKContainer containerWithIdentifier:ContainerID];
        CKDatabase *db = container.privateCloudDatabase;
        CKRecordID *key = [[CKRecordID alloc] initWithRecordName:[NSString stringWithFormat:@"slot-%d", slot + 1]];
        NSString *owner = expectedAccount ? @(expectedAccount) : nil;
        NSString *tag = expectedTag ? @(expectedTag) : nil;
        NSString *contents = save ? @(save) : nil;
        dispatch_semaphore_t done = dispatch_semaphore_create(0);
        __block NSDictionary *result = nil;
        [container fetchUserRecordIDWithCompletionHandler:^(CKRecordID *user, NSError *error) {
            if (generation != atomic_load(&accountGeneration) || !user || error || (owner && ![owner isEqual:user.recordName])) { dispatch_semaphore_signal(done); return; }
            [db fetchRecordWithID:key completionHandler:^(CKRecord *record, NSError *fetchError) {
                if (generation != atomic_load(&accountGeneration) || (fetchError && !([fetchError.domain isEqual:CKErrorDomain] && fetchError.code == CKErrorUnknownItem))) { dispatch_semaphore_signal(done); return; }
                NSString *revision = record.recordChangeTag ?: @"";
                if (!owner) {
                    NSString *json = @"";
                    if (record && ![record[@"deleted"] boolValue]) {
                        CKAsset *asset = record[@"payload"];
                        json = asset.fileURL ? [NSString stringWithContentsOfURL:asset.fileURL encoding:NSUTF8StringEncoding error:nil] : nil;
                        if (!json.length) { dispatch_semaphore_signal(done); return; }
                    }
                    result = @{@"account": user.recordName, @"tag": revision, @"contents": json};
                    dispatch_semaphore_signal(done);
                    return;
                }
                if (![revision isEqual:tag]) { dispatch_semaphore_signal(done); return; }
                CKRecord *updated = record ?: [[CKRecord alloc] initWithRecordType:@"ExpeditionSlot" recordID:key];
                NSURL *file = nil;
                if (contents.length) {
                    file = [[NSURL fileURLWithPath:NSTemporaryDirectory()] URLByAppendingPathComponent:NSUUID.UUID.UUIDString];
                    if (![contents writeToURL:file atomically:YES encoding:NSUTF8StringEncoding error:nil]) { dispatch_semaphore_signal(done); return; }
                    updated[@"payload"] = [[CKAsset alloc] initWithFileURL:file];
                } else updated[@"payload"] = nil;
                updated[@"deleted"] = @(contents.length == 0);
                // Saving the fetched record also compares its change tag on the server.
                [db saveRecord:updated completionHandler:^(CKRecord *saved, NSError *saveError) {
                    if (file) [[NSFileManager defaultManager] removeItemAtURL:file error:nil];
                    if (saved && !saveError) result = @{@"account": user.recordName, @"tag": saved.recordChangeTag};
                    dispatch_semaphore_signal(done);
                }];
            }];
        }];
        if (dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, 90 * NSEC_PER_SEC)) || generation != atomic_load(&accountGeneration) || !result) return NULL;
        NSData *encoded = [NSJSONSerialization dataWithJSONObject:result options:0 error:nil];
        return encoded ? strdup([[NSString alloc] initWithData:encoded encoding:NSUTF8StringEncoding].UTF8String) : NULL;
    }
}

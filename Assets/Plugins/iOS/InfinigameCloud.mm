#import <CloudKit/CloudKit.h>
#import <Security/Security.h>
#import <TargetConditionals.h>
#import <stdatomic.h>
#import <fcntl.h>
#import <sys/stat.h>
#import <unistd.h>

static atomic_uint accountGeneration;
static NSString *const ContainerID = @"iCloud.com.mikemcquaid.Infinigame";

// Hold the file lock until CloudKit finishes, even if the managed caller times out.
static void pruneUploads(NSURL *folder) {
    struct stat info;
    if (lstat(folder.fileSystemRepresentation, &info) || !S_ISDIR(info.st_mode)) return;
    NSFileManager *files = NSFileManager.defaultManager;
    for (NSURL *file in [files contentsOfDirectoryAtURL:folder includingPropertiesForKeys:nil options:0 error:nil]) {
        if (![[NSUUID alloc] initWithUUIDString:file.lastPathComponent]) continue;
        int fd = open(file.fileSystemRepresentation, O_RDONLY | O_EXLOCK | O_NONBLOCK | O_NOFOLLOW);
        if (fd < 0) continue;
        unlink(file.fileSystemRepresentation);
        close(fd);
    }
}

static NSFileHandle *stageUpload(NSURL *file, NSString *contents) {
    int fd = open(file.fileSystemRepresentation, O_WRONLY | O_CREAT | O_EXCL | O_EXLOCK | O_CLOEXEC, 0600);
    if (fd < 0) return nil;
    NSFileHandle *handle = [[NSFileHandle alloc] initWithFileDescriptor:fd closeOnDealloc:YES];
    if (![handle writeData:[contents dataUsingEncoding:NSUTF8StringEncoding] error:nil]) {
        unlink(file.fileSystemRepresentation);
        return nil;
    }
    return handle;
}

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
        NSURL *uploads = [[NSURL fileURLWithPath:NSTemporaryDirectory()] URLByAppendingPathComponent:@"Infinigame-CloudUploads" isDirectory:YES];
        static dispatch_once_t observe;
        dispatch_once(&observe, ^{
            pruneUploads(uploads);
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
                CKAsset *asset = record[@"payload"];
                NSURL *download = asset.fileURL;
                NSString *json = @"";
                if (!owner && record && ![record[@"deleted"] boolValue])
                    json = download ? [NSString stringWithContentsOfURL:download encoding:NSUTF8StringEncoding error:nil] : nil;
                if (download) [NSFileManager.defaultManager removeItemAtURL:download error:nil];
                if (generation != atomic_load(&accountGeneration) || (fetchError && !([fetchError.domain isEqual:CKErrorDomain] && fetchError.code == CKErrorUnknownItem))) { dispatch_semaphore_signal(done); return; }
                NSString *revision = record.recordChangeTag ?: @"";
                if (!owner) {
                    if (record && ![record[@"deleted"] boolValue] && !json.length) { dispatch_semaphore_signal(done); return; }
                    result = @{@"account": user.recordName, @"tag": revision, @"contents": json};
                    dispatch_semaphore_signal(done);
                    return;
                }
                if (![revision isEqual:tag]) { dispatch_semaphore_signal(done); return; }
                CKRecord *updated = record ?: [[CKRecord alloc] initWithRecordType:@"ExpeditionSlot" recordID:key];
                NSURL *file = nil;
                NSFileHandle *handle = nil;
                if (contents.length) {
                    [NSFileManager.defaultManager createDirectoryAtURL:uploads withIntermediateDirectories:YES attributes:nil error:nil];
                    file = [uploads URLByAppendingPathComponent:NSUUID.UUID.UUIDString];
                    handle = stageUpload(file, contents);
                    if (!handle) { dispatch_semaphore_signal(done); return; }
                    updated[@"payload"] = [[CKAsset alloc] initWithFileURL:file];
                } else updated[@"payload"] = nil;
                updated[@"deleted"] = @(contents.length == 0);
                // Saving the fetched record also compares its change tag on the server.
                [db saveRecord:updated completionHandler:^(CKRecord *saved, NSError *saveError) {
                    if (file) { unlink(file.fileSystemRepresentation); [handle closeAndReturnError:nil]; }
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

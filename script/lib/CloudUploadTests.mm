// Exercise the native staging files locally without opening a CloudKit container.
#import "../../Assets/Plugins/iOS/InfinigameCloud.mm"

int main(int argc, char **argv) {
    @autoreleasepool {
        NSFileManager *files = NSFileManager.defaultManager;
        NSURL *folder = [[NSURL fileURLWithPath:@(argv[1]) isDirectory:YES] URLByAppendingPathComponent:NSUUID.UUID.UUIDString];
        if (![files createDirectoryAtURL:folder withIntermediateDirectories:YES attributes:nil error:nil]) return 1;
        @try {
            NSURL *active = [folder URLByAppendingPathComponent:NSUUID.UUID.UUIDString];
            NSURL *abandoned = [folder URLByAppendingPathComponent:NSUUID.UUID.UUIDString];
            NSURL *other = [folder URLByAppendingPathComponent:@"unrelated"];
            NSFileHandle *writer = stageUpload(active, @"checkpoint");
            NSFileHandle *interrupted = stageUpload(abandoned, @"interrupted");
            if (!writer || !interrupted || ![interrupted closeAndReturnError:nil]) return 1;
            if (![@"keep" writeToURL:other atomically:NO encoding:NSUTF8StringEncoding error:nil]) return 1;
            pruneUploads(folder);
            if (![files fileExistsAtPath:other.path] || [files fileExistsAtPath:abandoned.path]) return 1;
            if (stageUpload(active, @"replacement") ||
                ![[NSString stringWithContentsOfURL:active encoding:NSUTF8StringEncoding error:nil] isEqual:@"checkpoint"]) return 1;
            if (![writer closeAndReturnError:nil]) return 1;
            pruneUploads(folder);
            return [files fileExistsAtPath:active.path] ? 1 : 0;
        } @finally {
            [files removeItemAtURL:folder error:nil];
        }
    }
}

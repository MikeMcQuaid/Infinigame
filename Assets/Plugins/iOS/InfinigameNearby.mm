#import <Foundation/Foundation.h>
#import <arpa/inet.h>

@interface InfinigameNearby : NSObject <NSNetServiceBrowserDelegate, NSNetServiceDelegate>
@property(strong) NSNetServiceBrowser *browser;
@property(strong) NSNetService *advert;
@property(strong) NSMutableDictionary<NSString *, NSNetService *> *services;
@property(strong) NSString *error;
@end
@implementation InfinigameNearby
- (void)netServiceBrowser:(NSNetServiceBrowser *)browser didFindService:(NSNetService *)service moreComing:(BOOL)more {
    self.services[service.name] = service;
    service.delegate = self;
    [service resolveWithTimeout:6];
}
- (void)netServiceBrowser:(NSNetServiceBrowser *)browser didRemoveService:(NSNetService *)service moreComing:(BOOL)more {
    [self.services removeObjectForKey:service.name];
}
- (void)netServiceBrowser:(NSNetServiceBrowser *)browser didNotSearch:(NSDictionary *)error {
    self.error = @"Allow Infinigame access to the local network in Settings.";
}
- (void)netService:(NSNetService *)service didNotPublish:(NSDictionary *)error {
    self.error = @"Could not advertise. Guests can still join by address.";
}
@end

static InfinigameNearby *nearby;
extern "C" void InfinigameNearbyStop(void) {
    [nearby.advert stop];
    [nearby.browser stop];
    for (NSNetService *service in nearby.services.allValues) [service stop];
    nearby = nil;
}
extern "C" void InfinigameNearbyStart(const char *name, int port) {
    InfinigameNearbyStop();
    nearby = [InfinigameNearby new];
    nearby.services = [NSMutableDictionary dictionary];
    if (port) {
        nearby.advert = [[NSNetService alloc] initWithDomain:@"local." type:@"_infinigame._tcp." name:@(name) port:port];
        nearby.advert.delegate = nearby;
        [nearby.advert publish];
    } else {
        nearby.browser = [NSNetServiceBrowser new];
        nearby.browser.delegate = nearby;
        [nearby.browser searchForServicesOfType:@"_infinigame._tcp." inDomain:@"local."];
    }
}
extern "C" const char *InfinigameNearbyList(void) {
    static NSString *result;
    NSMutableArray *lines = [NSMutableArray array];
    if (nearby.error) [lines addObject:nearby.error];
    for (NSNetService *service in nearby.services.allValues) {
        for (NSData *data in service.addresses) {
            if (data.length < sizeof(struct sockaddr_in)) continue;
            const struct sockaddr_in *address = (const struct sockaddr_in *)data.bytes;
            if (address->sin_family != AF_INET) continue;
            char ip[INET_ADDRSTRLEN];
            if (inet_ntop(AF_INET, &address->sin_addr, ip, sizeof(ip)))
                [lines addObject:[NSString stringWithFormat:@"%@\t%s", service.name, ip]];
            break;
        }
    }
    result = [lines componentsJoinedByString:@"\n"];
    return result.UTF8String;
}

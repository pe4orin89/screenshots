#import <Cocoa/Cocoa.h>

int main(int argc, const char *argv[]) {
    if (argc != 2) return 2;
    @autoreleasepool {
        NSString *target = [[NSString stringWithUTF8String:argv[1]] stringByResolvingSymlinksInPath];
        for (NSRunningApplication *app in NSWorkspace.sharedWorkspace.runningApplications) {
            if (![[app.bundleURL.path stringByResolvingSymlinksInPath] isEqualToString:target] || app.terminated) continue;
            [app terminate];
            for (int i = 0; i < 100 && !app.terminated; ++i) {
                [NSRunLoop.currentRunLoop runUntilDate:[NSDate dateWithTimeIntervalSinceNow:0.1]];
            }
            if (!app.terminated) {
                fprintf(stderr, "Screenshots is still open at %s. Quit it before updating.\n", argv[1]);
                return 1;
            }
        }
    }
    return 0;
}

#import <Cocoa/Cocoa.h>
#import <Carbon/Carbon.h>
#import <ServiceManagement/ServiceManagement.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>

static void (*shortcut_callback)(int) = NULL;
enum { ShortcutCount = 4 };
static EventHotKeyRef shortcuts[ShortcutCount];
static EventHandlerRef handler = NULL;
static NSString *const object_type = @"com.pavelshpagin.screenshots.object";

void ss_free(void *value) { free(value); }

int ss_reduce_motion(void) { return NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceMotion; }
int ss_reduce_transparency(void) { return NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceTransparency; }

int ss_login_item_status(void) { return (int)SMAppService.mainAppService.status; }

char *ss_set_login_item(int enabled) {
    @autoreleasepool {
        SMAppService *service = SMAppService.mainAppService;
        NSError *error = nil;
        BOOL success = enabled ? [service registerAndReturnError:&error] : [service unregisterAndReturnError:&error];
        return success ? NULL : strdup((error.localizedDescription ?: @"Could not change the login item.").UTF8String);
    }
}
void ss_error(const char *message) {
    @autoreleasepool {
        [NSApplication sharedApplication];
        NSAlert *alert = [[NSAlert alloc] init];
        alert.messageText = @"Screenshots could not start";
        alert.informativeText = [NSString stringWithUTF8String:message];
        [alert addButtonWithTitle:@"Close"];
        [alert runModal];
    }
}
char *ss_language(void) {
    @autoreleasepool { return strdup(([[NSLocale preferredLanguages] firstObject] ?: @"en").UTF8String); }
}
void ss_sample_color(void (*callback)(int, int, int, int)) {
    @autoreleasepool {
        NSColorSampler *sampler = [[NSColorSampler alloc] init];
        [sampler showSamplerWithSelectionHandler:^(NSColor *color) {
            NSColor *rgb = [color colorUsingColorSpace:[NSColorSpace sRGBColorSpace]];
            if (!rgb) callback(-1, -1, -1, -1);
            else callback((int)lround(rgb.redComponent * 255), (int)lround(rgb.greenComponent * 255), (int)lround(rgb.blueComponent * 255), (int)lround(rgb.alphaComponent * 255));
            (void)sampler; // Retain the sampler until its selection handler completes.
        }];
    }
}

typedef void (*RegionCallback)(int, int, int, int);

@interface SSRegionWindow : NSWindow
@end
@implementation SSRegionWindow
- (BOOL)canBecomeKeyWindow { return YES; }
@end

static RegionCallback region_callback;
static NSArray<NSWindow *> *region_windows;
static id region_screen_observer;
static id region_activation_observer;

static CGRect display_bounds(NSScreen *screen) {
    NSNumber *identifier = screen.deviceDescription[@"NSScreenNumber"];
    return identifier ? CGDisplayBounds(identifier.unsignedIntValue) : CGRectNull;
}

typedef struct { int x, y, width, height; } SSDisplay;

int ss_displays(int cursor_only, SSDisplay *output, int capacity) {
    @autoreleasepool {
        NSArray<NSScreen *> *screens = NSScreen.screens;
        if (cursor_only) {
            NSPoint pointer = NSEvent.mouseLocation;
            for (NSScreen *screen in screens) {
                if (!NSPointInRect(pointer, screen.frame)) continue;
                screens = @[screen];
                break;
            }
            if (screens.count > 1) screens = @[screens.firstObject];
        }
        int count = (int)screens.count;
        if (!output || capacity <= 0) return count;
        int written = 0;
        for (NSScreen *screen in screens) {
            if (written == capacity) break;
            CGRect bounds = CGRectIntegral(display_bounds(screen));
            if (CGRectIsEmpty(bounds)) continue;
            output[written++] = (SSDisplay){ (int)bounds.origin.x, (int)bounds.origin.y,
                (int)bounds.size.width, (int)bounds.size.height };
        }
        return written;
    }
}

uint32_t ss_foreground_window(void) {
    @autoreleasepool {
        pid_t pid = NSWorkspace.sharedWorkspace.frontmostApplication.processIdentifier;
        NSArray<NSDictionary *> *windows = CFBridgingRelease(CGWindowListCopyWindowInfo(
            kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, kCGNullWindowID));
        for (NSDictionary *window in windows) {
            if ([window[(__bridge NSString *)kCGWindowOwnerPID] intValue] != pid || [window[(__bridge NSString *)kCGWindowLayer] intValue] != 0) continue;
            CGRect bounds;
            if (CGRectMakeWithDictionaryRepresentation((__bridge CFDictionaryRef)window[(__bridge NSString *)kCGWindowBounds], &bounds) &&
                bounds.size.width >= 2 && bounds.size.height >= 2)
                return [window[(__bridge NSString *)kCGWindowNumber] unsignedIntValue];
        }
        return 0;
    }
}

int ss_region_available(int x, int y, int width, int height) {
    if (width < 2 || height < 2) return 0;
    CGRect region = CGRectMake(x, y, width, height);
    for (NSScreen *screen in NSScreen.screens) {
        if (CGRectContainsRect(display_bounds(screen), region)) return 1;
    }
    return 0;
}

static void finish_region(CGRect region) {
    RegionCallback callback = region_callback;
    if (!callback) return;
    region_callback = NULL;
    NSNotificationCenter *notifications = NSNotificationCenter.defaultCenter;
    if (region_screen_observer) [notifications removeObserver:region_screen_observer];
    if (region_activation_observer) [notifications removeObserver:region_activation_observer];
    region_screen_observer = nil;
    region_activation_observer = nil;
    for (NSWindow *window in region_windows) [window orderOut:nil];
    region_windows = nil;
    if (CGRectIsEmpty(region) || region.size.width < 2 || region.size.height < 2) callback(0, 0, 0, 0);
    else callback((int)region.origin.x, (int)region.origin.y, (int)region.size.width, (int)region.size.height);
}

@interface SSRegionView : NSView
@property(nonatomic, strong) NSScreen *display;
@property(nonatomic) NSPoint anchor;
@property(nonatomic) NSRect selection;
@end

@implementation SSRegionView
- (BOOL)acceptsFirstResponder { return YES; }
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (void)resetCursorRects { [self addCursorRect:self.bounds cursor:NSCursor.crosshairCursor]; }
- (void)drawRect:(NSRect)dirtyRect {
    [[NSColor colorWithWhite:0 alpha:0.28] setFill];
    NSRectFillUsingOperation(self.bounds, NSCompositingOperationCopy);
    if (NSIsEmptyRect(self.selection)) return;
    [NSColor.clearColor setFill];
    NSRectFillUsingOperation(self.selection, NSCompositingOperationClear);
    [NSColor.whiteColor setStroke];
    NSBezierPath *outline = [NSBezierPath bezierPathWithRect:NSInsetRect(self.selection, 0.5, 0.5)];
    outline.lineWidth = 1;
    [outline stroke];
}
- (void)mouseDown:(NSEvent *)event {
    self.anchor = [self convertPoint:event.locationInWindow fromView:nil];
    self.selection = NSZeroRect;
    self.needsDisplay = YES;
}
- (void)mouseDragged:(NSEvent *)event {
    NSPoint point = [self convertPoint:event.locationInWindow fromView:nil];
    self.selection = NSIntersectionRect(self.bounds, NSMakeRect(MIN(point.x, self.anchor.x), MIN(point.y, self.anchor.y),
        fabs(point.x - self.anchor.x), fabs(point.y - self.anchor.y)));
    self.needsDisplay = YES;
}
- (void)mouseUp:(NSEvent *)event {
    [self mouseDragged:event];
    if (self.selection.size.width < 2 || self.selection.size.height < 2) { finish_region(CGRectNull); return; }
    CGRect display = display_bounds(self.display);
    if (CGRectIsEmpty(display)) { finish_region(CGRectNull); return; }
    // NSView grows upwards. Quartz and screencapture use a top-left origin.
    CGFloat scale_x = display.size.width / self.bounds.size.width;
    CGFloat scale_y = display.size.height / self.bounds.size.height;
    CGRect region = CGRectMake(display.origin.x + NSMinX(self.selection) * scale_x,
        display.origin.y + (NSMaxY(self.bounds) - NSMaxY(self.selection)) * scale_y,
        self.selection.size.width * scale_x, self.selection.size.height * scale_y);
    finish_region(CGRectIntersection(display, CGRectIntegral(region)));
}
- (void)keyDown:(NSEvent *)event {
    if (event.keyCode == kVK_Escape) finish_region(CGRectNull);
    else [super keyDown:event];
}
- (void)rightMouseDown:(NSEvent *)event { finish_region(CGRectNull); }
@end

void ss_select_region(RegionCallback callback) {
    @autoreleasepool {
        NSArray<NSScreen *> *screens = NSScreen.screens;
        if (region_callback || screens.count == 0) { callback(0, 0, 0, 0); return; }
        region_callback = callback;
        NSMutableArray<NSWindow *> *windows = [NSMutableArray arrayWithCapacity:screens.count];
        NSWindow *key_window = nil;
        NSPoint mouse = NSEvent.mouseLocation;
        [NSApp activate];
        for (NSScreen *display in screens) {
            NSRect frame = display.frame;
            NSWindow *window = [[SSRegionWindow alloc] initWithContentRect:frame styleMask:NSWindowStyleMaskBorderless
                backing:NSBackingStoreBuffered defer:NO];
            window.releasedWhenClosed = NO;
            window.opaque = NO;
            window.backgroundColor = NSColor.clearColor;
            window.hasShadow = NO;
            window.level = NSScreenSaverWindowLevel;
            window.collectionBehavior = NSWindowCollectionBehaviorCanJoinAllSpaces | NSWindowCollectionBehaviorFullScreenAuxiliary;
            SSRegionView *view = [[SSRegionView alloc] initWithFrame:NSMakeRect(0, 0, frame.size.width, frame.size.height)];
            view.display = display;
            window.contentView = view;
            [window makeFirstResponder:view];
            [windows addObject:window];
            [window orderFrontRegardless];
            if (NSPointInRect(mouse, frame)) key_window = window;
        }
        region_windows = windows;
        [(key_window ?: windows.firstObject) makeKeyWindow];
        NSNotificationCenter *notifications = NSNotificationCenter.defaultCenter;
        region_screen_observer = [notifications addObserverForName:NSApplicationDidChangeScreenParametersNotification
            object:nil queue:nil usingBlock:^(NSNotification *note) { finish_region(CGRectNull); }];
        region_activation_observer = [notifications addObserverForName:NSApplicationDidResignActiveNotification
            object:nil queue:nil usingBlock:^(NSNotification *note) { finish_region(CGRectNull); }];
    }
}

int ss_clipboard_write(const void *bytes, int length, const char *object_json) {
    @autoreleasepool {
        if (!bytes || length <= 0) return 0;
        NSPasteboard *pasteboard = [NSPasteboard generalPasteboard];
        [pasteboard clearContents];
        BOOL result = [pasteboard setData:[NSData dataWithBytes:bytes length:(NSUInteger)length] forType:NSPasteboardTypePNG];
        if (object_json) [pasteboard setString:[NSString stringWithUTF8String:object_json] forType:object_type];
        return result ? 1 : 0;
    }
}
int ss_clipboard_read(void **output, int *length) {
    @autoreleasepool {
        *output = NULL; *length = 0;
        NSPasteboard *pasteboard = [NSPasteboard generalPasteboard];
        NSData *data = [pasteboard dataForType:NSPasteboardTypePNG];
        if (!data) {
            NSImage *image = [[NSImage alloc] initWithPasteboard:pasteboard];
            if (image) {
                NSBitmapImageRep *rep = [NSBitmapImageRep imageRepWithData:[image TIFFRepresentation]];
                data = [rep representationUsingType:NSBitmapImageFileTypePNG properties:@{}];
            }
        }
        if (!data || data.length > 320000000) return 0;
        *output = malloc(data.length);
        if (!*output) return 0;
        memcpy(*output, data.bytes, data.length); *length = (int)data.length;
        return 1;
    }
}
char *ss_clipboard_object(void) {
    @autoreleasepool {
        NSString *value = [[NSPasteboard generalPasteboard] stringForType:object_type];
        return value ? strdup(value.UTF8String) : NULL;
    }
}
void ss_clipboard_text(const char *text) {
    @autoreleasepool {
        NSPasteboard *pasteboard = [NSPasteboard generalPasteboard];
        [pasteboard clearContents];
        [pasteboard setString:[NSString stringWithUTF8String:text] forType:NSPasteboardTypeString];
    }
}
static OSStatus hotkey_event(EventHandlerCallRef next, EventRef event, void *data) {
    EventHotKeyID key;
    if (!shortcut_callback ||
        GetEventParameter(event, kEventParamDirectObject, typeEventHotKeyID, NULL, sizeof(key), NULL, &key) != noErr ||
        key.signature != 'ScSh' || key.id >= ShortcutCount)
        return eventNotHandledErr;
    shortcut_callback((int)key.id);
    return noErr;
}
void ss_hotkeys_stop(void) {
    for (int i = 0; i < ShortcutCount; ++i) if (shortcuts[i]) { UnregisterEventHotKey(shortcuts[i]); shortcuts[i] = NULL; }
    if (handler) { RemoveEventHandler(handler); handler = NULL; }
    shortcut_callback = NULL;
}
int ss_hotkeys_start(void (*callback)(int), const unsigned char *symbols, const unsigned char *modifiers) {
    ss_hotkeys_stop(); shortcut_callback = callback;
    EventTypeSpec type = { kEventClassKeyboard, kEventHotKeyPressed };
    if (InstallApplicationEventHandler(hotkey_event, 1, &type, NULL, &handler) != noErr) return 0;
    const UInt32 letters[] = {
        kVK_ANSI_A, kVK_ANSI_B, kVK_ANSI_C, kVK_ANSI_D, kVK_ANSI_E, kVK_ANSI_F, kVK_ANSI_G,
        kVK_ANSI_H, kVK_ANSI_I, kVK_ANSI_J, kVK_ANSI_K, kVK_ANSI_L, kVK_ANSI_M, kVK_ANSI_N,
        kVK_ANSI_O, kVK_ANSI_P, kVK_ANSI_Q, kVK_ANSI_R, kVK_ANSI_S, kVK_ANSI_T, kVK_ANSI_U,
        kVK_ANSI_V, kVK_ANSI_W, kVK_ANSI_X, kVK_ANSI_Y, kVK_ANSI_Z
    };
    const UInt32 digits[] = {
        kVK_ANSI_0, kVK_ANSI_1, kVK_ANSI_2, kVK_ANSI_3, kVK_ANSI_4,
        kVK_ANSI_5, kVK_ANSI_6, kVK_ANSI_7, kVK_ANSI_8, kVK_ANSI_9
    };
    const UInt32 functions[] = {
        kVK_F1, kVK_F2, kVK_F3, kVK_F4, kVK_F5, kVK_F6, kVK_F7, kVK_F8, kVK_F9, kVK_F10,
        kVK_F11, kVK_F12, kVK_F13, kVK_F14, kVK_F15, kVK_F16, kVK_F17, kVK_F18, kVK_F19, kVK_F20
    };
    int registered = 0;
    for (int i = 0; i < ShortcutCount; ++i) {
        EventHotKeyID identity = { 'ScSh', (UInt32)i };
        unsigned int symbol = symbols[i];
        UInt32 key;
        if (symbol >= 'A' && symbol <= 'Z') key = letters[symbol - 'A'];
        else if (symbol >= '0' && symbol <= '9') key = digits[symbol - '0'];
        else if (symbol >= 129 && symbol <= 148) key = functions[symbol - 129];
        else continue;
        UInt32 flags = 0;
        if (modifiers[i] & 1) flags |= controlKey;
        if (modifiers[i] & 2) flags |= optionKey;
        if (modifiers[i] & 4) flags |= shiftKey;
        if (modifiers[i] & 8) flags |= cmdKey;
        if (RegisterEventHotKey(key, flags, identity, GetApplicationEventTarget(), 0, &shortcuts[i]) == noErr) registered |= 1 << i;
    }
    return registered;
}

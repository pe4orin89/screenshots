#import <Cocoa/Cocoa.h>
#import <Carbon/Carbon.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>

static void (*shortcut_callback)(int) = NULL;
static EventHotKeyRef shortcuts[3] = { NULL, NULL, NULL };
static EventHandlerRef handler = NULL;
static NSString *const object_type = @"com.pavelshpagin.screenshots.object";

void ss_free(void *value) { free(value); }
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
        key.signature != 'ScSh' || key.id >= 3)
        return eventNotHandledErr;
    shortcut_callback((int)key.id);
    return noErr;
}
void ss_hotkeys_stop(void) {
    for (int i = 0; i < 3; ++i) if (shortcuts[i]) { UnregisterEventHotKey(shortcuts[i]); shortcuts[i] = NULL; }
    if (handler) { RemoveEventHandler(handler); handler = NULL; }
    shortcut_callback = NULL;
}
int ss_hotkeys_start(void (*callback)(int), const unsigned char *letters, const unsigned char *modifiers) {
    ss_hotkeys_stop(); shortcut_callback = callback;
    EventTypeSpec type = { kEventClassKeyboard, kEventHotKeyPressed };
    if (InstallApplicationEventHandler(hotkey_event, 1, &type, NULL, &handler) != noErr) return 0;
    const UInt32 keys[] = {
        kVK_ANSI_A, kVK_ANSI_B, kVK_ANSI_C, kVK_ANSI_D, kVK_ANSI_E, kVK_ANSI_F, kVK_ANSI_G,
        kVK_ANSI_H, kVK_ANSI_I, kVK_ANSI_J, kVK_ANSI_K, kVK_ANSI_L, kVK_ANSI_M, kVK_ANSI_N,
        kVK_ANSI_O, kVK_ANSI_P, kVK_ANSI_Q, kVK_ANSI_R, kVK_ANSI_S, kVK_ANSI_T, kVK_ANSI_U,
        kVK_ANSI_V, kVK_ANSI_W, kVK_ANSI_X, kVK_ANSI_Y, kVK_ANSI_Z
    };
    int registered = 0;
    for (int i = 0; i < 3; ++i) {
        EventHotKeyID identity = { 'ScSh', (UInt32)i };
        unsigned int letter = letters[i] - 'A';
        if (letter >= sizeof(keys) / sizeof(*keys)) continue;
        UInt32 flags = 0;
        if (modifiers[i] & 1) flags |= controlKey;
        if (modifiers[i] & 2) flags |= optionKey;
        if (modifiers[i] & 4) flags |= shiftKey;
        if (modifiers[i] & 8) flags |= cmdKey;
        if (RegisterEventHotKey(keys[letter], flags, identity, GetApplicationEventTarget(), 0, &shortcuts[i]) == noErr) registered |= 1 << i;
    }
    return registered;
}

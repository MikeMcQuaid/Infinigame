#import <TargetConditionals.h>
#if TARGET_OS_OSX
#import <AppKit/AppKit.h>
#else
#import <UIKit/UIKit.h>
extern "C" UIViewController *UnityGetGLViewController(void);
#endif

@interface IGPilotEntry : NSObject
#if TARGET_OS_OSX
<NSTextFieldDelegate>
@property(strong) NSAlert *alert;
@property(strong) NSTextField *field;
#else
<UITextFieldDelegate>
@property(strong) UIAlertController *alert;
@property(strong) UITextField *field;
#endif
@property(copy) NSString *reported;
@property(copy) NSString *accepted;
@property NSInteger limit, result;
@end

@implementation IGPilotEntry
- (NSString *)text {
#if TARGET_OS_OSX
    return self.field.currentEditor.string ?: self.field.stringValue;
#else
    return self.field.text ?: @"";
#endif
}
- (BOOL)valid {
    return self.text.length <= self.limit && [self.text stringByTrimmingCharactersInSet:NSCharacterSet.whitespaceAndNewlineCharacterSet].length > 0;
}
- (void)changed {
#if TARGET_OS_OSX
    self.alert.buttons.firstObject.enabled = self.valid;
#else
    self.alert.preferredAction.enabled = self.valid;
#endif
}
#if TARGET_OS_OSX
- (void)controlTextDidChange:(NSNotification *)note { [self changed]; }
- (void)submit:(id)sender { if (self.valid) [self.alert.buttons.firstObject performClick:sender]; }
#else
- (BOOL)textFieldShouldReturn:(UITextField *)field {
    if (field.markedTextRange) return YES;
    if (self.valid) {
        self.accepted = self.text;
        self.result = 1;
        [self.alert dismissViewControllerAnimated:YES completion:nil];
    }
    return NO;
}
#endif
@end

static IGPilotEntry *entry;

extern "C" void InfinigameTextClose(void) {
    IGPilotEntry *closing = entry;
    entry = nil;
#if TARGET_OS_OSX
    if (closing.alert.window.sheetParent) [closing.alert.window.sheetParent endSheet:closing.alert.window returnCode:NSModalResponseCancel];
#else
    if (closing.alert.presentingViewController && !closing.alert.isBeingDismissed) [closing.alert dismissViewControllerAnimated:NO completion:nil];
#endif
}

extern "C" int InfinigameTextOpen(const char *title, const char *initial, int limit) {
    InfinigameTextClose();
    IGPilotEntry *edit = [IGPilotEntry new];
    edit.limit = limit;
    edit.reported = @(initial);
    NSString *button = limit == 15 ? @"Continue" : @"Save";
    __weak IGPilotEntry *weakEdit = edit;
#if TARGET_OS_OSX
    NSWindow *window = NSApp.mainWindow ?: NSApp.keyWindow ?: NSApp.orderedWindows.firstObject;
    if (!window || window.attachedSheet) return 0;
    edit.alert = [NSAlert new];
    edit.alert.messageText = @(title);
    [edit.alert addButtonWithTitle:button];
    [edit.alert addButtonWithTitle:@"Cancel"].keyEquivalent = @"\033";
    edit.field = [[NSTextField alloc] initWithFrame:NSMakeRect(0, 0, 300, 24)];
    edit.field.stringValue = edit.reported;
    edit.field.delegate = edit;
    edit.field.target = edit;
    edit.field.action = @selector(submit:);
    edit.alert.accessoryView = edit.field;
    edit.alert.window.initialFirstResponder = edit.field;
    [edit.alert beginSheetModalForWindow:window completionHandler:^(NSModalResponse response) {
        IGPilotEntry *current = weakEdit;
        current.accepted = current.text;
        current.result = response == NSAlertFirstButtonReturn ? 1 : -1;
    }];
    [edit.alert.window makeFirstResponder:edit.field];
#else
    UIViewController *presenter = UnityGetGLViewController();
    if (!presenter.view.window || presenter.presentedViewController) return 0;
    edit.alert = [UIAlertController alertControllerWithTitle:@(title) message:nil preferredStyle:UIAlertControllerStyleAlert];
    [edit.alert addTextFieldWithConfigurationHandler:^(UITextField *field) {
        field.text = weakEdit.reported;
        field.delegate = weakEdit;
        field.autocorrectionType = UITextAutocorrectionTypeNo;
        field.autocapitalizationType = UITextAutocapitalizationTypeNone;
        field.keyboardType = limit == 15 ? UIKeyboardTypeNumbersAndPunctuation : UIKeyboardTypeDefault;
        field.returnKeyType = UIReturnKeyDone;
        [field addTarget:weakEdit action:@selector(changed) forControlEvents:UIControlEventEditingChanged];
    }];
    edit.field = edit.alert.textFields.firstObject;
    [edit.alert addAction:[UIAlertAction actionWithTitle:@"Cancel" style:UIAlertActionStyleCancel handler:^(UIAlertAction *action) {
        weakEdit.result = -1;
    }]];
    UIAlertAction *save = [UIAlertAction actionWithTitle:button style:UIAlertActionStyleDefault handler:^(UIAlertAction *action) {
        IGPilotEntry *current = weakEdit;
        current.accepted = current.text;
        current.result = 1;
    }];
    [edit.alert addAction:save];
    edit.alert.preferredAction = save;
    [presenter presentViewController:edit.alert animated:YES completion:^{ [weakEdit.field becomeFirstResponder]; }];
#endif
    entry = edit;
    [edit changed];
    return 1;
}

// 0 is unchanged, 2 is a live edit, 1 accepts and -1 cancels.
extern "C" int InfinigameTextPoll(char *buffer, int length) {
    if (!entry) return -1;
    NSString *value = entry.accepted ?: entry.text;
    int result = (int)entry.result;
    if (!result && [value isEqualToString:entry.reported]) return 0;
    entry.reported = value;
    // A paste may temporarily exceed the limit. Leave the complete edit visible in the native field.
    if (![value getCString:buffer maxLength:length encoding:NSUTF8StringEncoding]) buffer[0] = 0;
    if (result) entry = nil;
    return result ?: 2;
}

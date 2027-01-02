#import <UIKit/UIKit.h>

// Matches Core.Utilities.Feedback.HapticCue.
enum class HapticCue : int {
    Selection = 0,
    Impact = 1,
    Success = 2,
    Error = 3
};

static void PlayHaptic(HapticCue cue)
{
    if (@available(iOS 10.0, *)) {
        switch (cue) {
            case HapticCue::Selection: {
                static UISelectionFeedbackGenerator *selection = [UISelectionFeedbackGenerator new];
                [selection selectionChanged];
                break;
            }
            case HapticCue::Impact: {
                static UIImpactFeedbackGenerator *impact =
                    [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleMedium];
                [impact impactOccurred];
                break;
            }
            case HapticCue::Success:
            case HapticCue::Error: {
                static UINotificationFeedbackGenerator *notification = [UINotificationFeedbackGenerator new];
                [notification notificationOccurred:cue == HapticCue::Success
                    ? UINotificationFeedbackTypeSuccess
                    : UINotificationFeedbackTypeError];
                break;
            }
        }
    }
}

extern "C" void IkarGamesCorePlayHaptic(int cue)
{
    if ([NSThread isMainThread]) {
        PlayHaptic(static_cast<HapticCue>(cue));
    } else {
        dispatch_async(dispatch_get_main_queue(), ^{
            PlayHaptic(static_cast<HapticCue>(cue));
        });
    }
}

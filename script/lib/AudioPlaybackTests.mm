#import "../../Assets/Plugins/iOS/InfinigameVoice.mm"

int main() {
    @autoreleasepool {
        AVAudioSession *audio = AVAudioSession.sharedInstance;
        if (![audio setCategory:AVAudioSessionCategoryAmbient error:nil]) return 1;
        InfinigameAudioPlayback();
        if (![audio.category isEqualToString:AVAudioSessionCategoryPlayback] ||
            !(audio.categoryOptions & AVAudioSessionCategoryOptionMixWithOthers)) return 2;

        // Exercise an audio route change during dictation without opening a microphone.
        recordingSession = [audio setCategory:AVAudioSessionCategoryPlayAndRecord mode:AVAudioSessionModeMeasurement
                                      options:AVAudioSessionCategoryOptionDefaultToSpeaker error:nil];
        if (!recordingSession) return 3;
        InfinigameAudioPlayback();
        if (![audio.category isEqualToString:AVAudioSessionCategoryPlayAndRecord]) return 4;
        InfinigameVoiceCancel();
        if (![audio.category isEqualToString:AVAudioSessionCategoryPlayback] ||
            ![audio.mode isEqualToString:AVAudioSessionModeDefault] ||
            !(audio.categoryOptions & AVAudioSessionCategoryOptionMixWithOthers)) return 5;
        return 0;
    }
}

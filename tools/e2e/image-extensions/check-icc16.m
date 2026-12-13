// Optional macOS reference check. Run from artifacts/image/icc16 after the browser tests.
#import <Foundation/Foundation.h>
#import <ColorSync/ColorSync.h>

enum { count = 17 * 17 * 17, profiles = 5 };

static NSDictionary *step(int index, CFStringRef direction) {
    NSData *data = [NSData dataWithContentsOfFile:[NSString stringWithFormat:@"%d.icc", index]];
    if (!data) abort();
    id profile = CFBridgingRelease(ColorSyncProfileCreate((__bridge CFDataRef)data, NULL));
    if (!profile) abort();
    return @{(__bridge NSString *)kColorSyncProfile: profile,
             (__bridge NSString *)kColorSyncTransformTag: (__bridge NSString *)direction,
             (__bridge NSString *)kColorSyncRenderingIntent: (__bridge NSString *)kColorSyncRenderingIntentRelative,
             (__bridge NSString *)kColorSyncBlackPointCompensation: @NO};
}

int main(void) {
    @autoreleasepool {
        NSData *grid = [NSData dataWithContentsOfFile:@"grid.rgba64le"];
        if (grid.length != count * 8) return 1;
        const uint16_t *src = grid.bytes;
        float rgb[count * 3], result[count * 3];
        for (int i = 0; i < count * 3; i++)
            rgb[i] = src[i / 3 * 4 + i % 3] / 65535.f;

        int failed = 0;
        puts("browser,source,destination,samples,exact,meanAbsoluteError,maxAbsoluteError,alphaDifferences");
        for (NSString *browser in @[@"chromium", @"webkit"]) {
            NSData *output = [NSData dataWithContentsOfFile:[NSString stringWithFormat:@"0/%@.rgba64le", browser]];
            if (output.length != profiles * profiles * grid.length) return 1;
            const uint16_t *actual = output.bytes;
            for (int s = 0; s < profiles; s++)
            for (int d = 0; d < profiles; d++, actual += 4 * count) {
                NSArray *sequence = @[step(s, kColorSyncTransformDeviceToPCS), step(d, kColorSyncTransformPCSToDevice)];
                NSDictionary *options = @{(__bridge NSString *)kColorSyncConvertQuality: (__bridge NSString *)kColorSyncBestQuality};
                ColorSyncTransformRef transform = ColorSyncTransformCreate((__bridge CFArrayRef)sequence, (__bridge CFDictionaryRef)options);
                if (!transform) return 1;
                bool ok = ColorSyncTransformConvert(transform, count, 1,
                    result, kColorSync32BitFloat, kColorSyncAlphaNone, sizeof result,
                    rgb, kColorSync32BitFloat, kColorSyncAlphaNone, sizeof rgb, NULL);
                CFRelease(transform);
                if (!ok) return 1;
                int maximum = 0, exact = 0, alpha = 0;
                long total = 0;
                for (int i = 0; i < count; i++) {
                    if (actual[i*4+3] != src[i*4+3]) alpha++;
                    for (int j = 0; j < 3; j++) {
                        double x = result[3*i+j];
                        if (!isfinite(x)) return 1;
                        int delta = abs(actual[4*i+j] - (int)lround(65535 * fmin(1, fmax(0, x))));
                        if (!delta) exact++;
                        if (delta > maximum) maximum = delta;
                        total += delta;
                    }
                }
                printf("%s,%d,%d,%d,%d,%.8f,%d,%d\n", browser.UTF8String, s, d, count * 3,
                    exact, total / (count * 3.), maximum, alpha);
                if (alpha || maximum > 8) failed = 1;
            }
        }
        return failed;
    }
}

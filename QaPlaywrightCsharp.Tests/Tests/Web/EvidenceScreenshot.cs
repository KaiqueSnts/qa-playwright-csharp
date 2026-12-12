using Microsoft.Playwright;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

internal static class EvidenceScreenshot
{
    public static Task<byte[]> CaptureAsync(IPage page, string path) =>
        page.ScreenshotAsync(new()
        {
            Path = path,
            FullPage = true,
            Mask = [page.Locator("input, textarea, select, [contenteditable], iframe, object, embed, [data-test='payment-info-value']")]
        });
}

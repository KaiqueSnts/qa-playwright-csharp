using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

public abstract class WebTestBase : PageTest
{
    private bool _tracingStarted;

    [SetUp]
    public async Task StartTracingAsync()
    {
        await Context.Tracing.StartAsync(new TracingStartOptions
        {
            Title = TestContext.CurrentContext.Test.FullName,
            Screenshots = true,
            Snapshots = true,
            Sources = false
        });
        _tracingStarted = true;
    }

    [TearDown]
    public async Task CaptureFailureEvidenceAsync()
    {
        if (!_tracingStarted)
        {
            return;
        }

        _tracingStarted = false;
        if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed)
        {
            await Context.Tracing.StopAsync(new TracingStopOptions());
            return;
        }

        string? evidenceDirectory = null;
        try
        {
            var testName = TestContext.CurrentContext.Test.FullName
                ?? TestContext.CurrentContext.Test.Name;
            var safeTestName = Regex.Replace(testName, @"[^A-Za-z0-9._-]", "_");
            if (safeTestName.Length > 100)
            {
                safeTestName = safeTestName[..100];
            }

            var evidenceRoot = EvidenceDirectory.Resolve("PLAYWRIGHT_EVIDENCE_DIR", "Failures");
            evidenceDirectory = Path.Combine(
                evidenceRoot,
                $"{safeTestName}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(evidenceDirectory);
        }
        catch (Exception exception)
        {
            TestContext.Error.WriteLine($"Could not create failure evidence directory: {exception.GetType().Name}");
        }

        if (evidenceDirectory is not null)
        {
            var screenshotPath = Path.Combine(evidenceDirectory, "screenshot.png");
            try
            {
                await EvidenceScreenshot.CaptureAsync(Page, screenshotPath);
                TestContext.AddTestAttachment(screenshotPath, "Playwright screenshot for failed test");
            }
            catch (Exception exception)
            {
                TestContext.Error.WriteLine($"Could not capture failure screenshot: {exception.GetType().Name}");
            }
        }

        try
        {
            if (evidenceDirectory is null)
            {
                await Context.Tracing.StopAsync(new TracingStopOptions());
                return;
            }

            var tracePath = Path.Combine(evidenceDirectory, "trace.zip");
            await Context.Tracing.StopAsync(new TracingStopOptions { Path = tracePath });
            TestContext.AddTestAttachment(tracePath, "Playwright trace for failed test");
        }
        catch (Exception exception)
        {
            TestContext.Error.WriteLine($"Could not save failure trace: {exception.GetType().Name}");
        }
    }
}

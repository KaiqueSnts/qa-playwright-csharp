using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using QaPlaywrightCsharp.Tests.Pages;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

[TestFixture]
[Category("KnownDefect")]
[Explicit("Select the KnownDefect category to reproduce intentional SauceDemo defects.")]
public sealed class KnownDefectTest : BrowserTest
{
    private const string StandardUser = "standard_user";
    private const string ProblemUser = "problem_user";
    private const string DemoPassword = "secret_sauce";
    private const string Backpack = "Sauce Labs Backpack";
    private const string FleeceJacket = "Sauce Labs Fleece Jacket";
    private static readonly string RunId = $"{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}_{Guid.NewGuid():N}";

    [Test]
    public Task BUG001_EnteringLastNameShouldNotOverwriteFirstNameOrBlockCheckout() =>
        ReproduceAsync("BUG-001",
            "Checkout must preserve the buyer names and advance to the order overview.",
            ObserveCheckoutAsync);

    [Test]
    public Task BUG002_BackpackLinkShouldOpenBackpackDetails() =>
        ReproduceAsync("BUG-002",
            "The Backpack link must show Sauce Labs Backpack at $29.99.",
            ObserveDetailsAsync);

    [Test]
    public Task BUG003_FleeceJacketShouldBeAddedToCart() =>
        ReproduceAsync("BUG-003",
            "Adding the Fleece Jacket must put one unit of each product in the cart and set the badge to 2.",
            ObserveCartAsync);

    private async Task<Observation> ObserveCheckoutAsync(IPage page, InventoryPage inventory)
    {
        const string first = "Avery";
        const string last = "Example";
        const string postal = "01000-000";

        await inventory.AddProductToCartAsync(Backpack);
        await inventory.OpenCartAsync();
        await Expect(page).ToHaveURLAsync(new Regex(@"/cart\.html$"));
        var cart = new CartPage(page);
        await Expect(cart.ProductQuantity(Backpack)).ToHaveTextAsync("1");
        await cart.StartCheckoutAsync();
        await Expect(page).ToHaveURLAsync(new Regex(@"/checkout-step-one\.html$"));

        var checkout = new CheckoutPage(page);
        await checkout.FillBuyerInformationAsync(first, last, postal);
        var firstName = await checkout.FirstName.InputValueAsync();
        var lastName = await checkout.LastName.InputValueAsync();
        var postalCode = await checkout.PostalCode.InputValueAsync();
        await checkout.ContinueAsync();
        await Expect(checkout.Subtotal.Or(checkout.ErrorMessage)).ToBeVisibleAsync();

        var route = new Uri(page.Url).AbsolutePath;
        var error = await checkout.ErrorMessage.IsVisibleAsync()
            ? await checkout.ErrorMessage.InnerTextAsync()
            : null;
        return new Observation(
            firstName == first && lastName == last && postalCode == postal
                && route == "/checkout-step-two.html" && error is null,
            firstName == last && lastName == "" && postalCode == postal
                && route == "/checkout-step-one.html" && error == "Error: Last Name is required",
            new { firstName, lastName, postalCode, route, error });
    }

    private async Task<Observation> ObserveDetailsAsync(IPage page, InventoryPage inventory)
    {
        await inventory.OpenProductDetailsAsync(Backpack);
        await Expect(page).ToHaveURLAsync(new Regex(@"/inventory-item\.html\?id=\d+$"));
        await Expect(inventory.ProductDetailName).ToBeVisibleAsync();
        await Expect(inventory.ProductDetailPrice).ToBeVisibleAsync();

        var name = (await inventory.ProductDetailName.InnerTextAsync()).Trim();
        var price = (await inventory.ProductDetailPrice.InnerTextAsync()).Trim();
        return new Observation(
            name == Backpack && price == "$29.99",
            name == FleeceJacket && price == "$49.99",
            new { name, price });
    }

    private async Task<Observation> ObserveCartAsync(IPage page, InventoryPage inventory)
    {
        await inventory.AddProductToCartAsync(Backpack);
        await Expect(inventory.CartBadge).ToHaveTextAsync("1");
        await inventory.AddProductToCartAsync(FleeceJacket);
        await inventory.OpenCartAsync();
        await Expect(page).ToHaveURLAsync(new Regex(@"/cart\.html$"));

        var cart = new CartPage(page);
        var state = await cart.ObserveReadyCartAsync(Backpack, FleeceJacket);
        return new Observation(
            state is { Badge: "2", ItemCount: 2, BackpackQuantity: "1", FleeceQuantity: "1" },
            state is { Badge: "1", ItemCount: 1, BackpackQuantity: "1", FleeceQuantity: null },
            new { state.Badge, state.ItemCount, state.BackpackQuantity, state.FleeceQuantity });
    }

    private async Task ReproduceAsync(
        string bugId, string expectation, Func<IPage, InventoryPage, Task<Observation>> observe)
    {
        var startedAtUtc = DateTimeOffset.UtcNow;
        var elapsed = Stopwatch.StartNew();
        var directory = Path.Combine(EvidenceDirectory.Resolve("PLAYWRIGHT_KNOWN_DEFECT_EVIDENCE_DIR", "KnownDefects"), RunId, bugId);
        Directory.CreateDirectory(directory);

        var control = await RecordSessionAsync(directory, "expected", StandardUser, observe);
        var reproduction = await RecordSessionAsync(directory, "observed", ProblemUser, observe);

        var (outcome, reason) = (control, reproduction) switch
        {
            ({ Errors.Count: > 0 }, _) or (_, { Errors.Count: > 0 }) =>
                (Outcome.UnexpectedFailure, "At least one browser session or evidence collection step failed."),
            ({ Observation.MatchesExpected: not true }, _) =>
                (Outcome.UnexpectedFailure, "The standard_user control did not meet the expected behavior."),
            (_, { Observation.MatchesKnownDefect: true }) =>
                (Outcome.Reproduced, "problem_user exhibited the known defect."),
            (_, { Observation.MatchesExpected: true }) =>
                (Outcome.NotReproduced, "Both users met the expected behavior. The defect may have been corrected."),
            _ => (Outcome.UnexpectedFailure, "problem_user exhibited a different behavior from the known defect.")
        };

        var report = new
        {
            bugId, runId = RunId, startedAtUtc, durationMs = elapsed.ElapsedMilliseconds,
            browser = Browser.BrowserType.Name, browserVersion = Browser.Version,
            outcome, reason, expectation, control, reproduction
        };
        await File.WriteAllTextAsync(Path.Combine(directory, "result.json"), JsonSerializer.Serialize(report,
            new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Converters = { new JsonStringEnumConverter() }
            }));
        await File.WriteAllLinesAsync(Path.Combine(directory, "run.log"),
        [
            $"{startedAtUtc:O} {bugId} [{outcome}] {reason}",
            $"Browser: {report.browser} {report.browserVersion}. Duration: {report.durationMs} ms.",
            $"Expected behavior: {expectation}",
            $"Control: {SessionSummary(control)}",
            $"Reproduction: {SessionSummary(reproduction)}"
        ]);

        TestContext.Out.WriteLine($"KnownDefect {bugId} {RunId} {outcome}");
        Assert.That(outcome, Is.EqualTo(Outcome.NotReproduced), $"[{outcome}] {expectation} {reason}");
    }

    private static string SessionSummary(Session session) =>
        $"{session.User}: expected={session.Observation?.MatchesExpected}; " +
        $"known defect={session.Observation?.MatchesKnownDefect}; " +
        $"duration={session.DurationMs} ms; errors={string.Join(", ", session.Errors)}";

    private async Task<Session> RecordSessionAsync(
        string directory, string role, string user, Func<IPage, InventoryPage, Task<Observation>> observe)
    {
        var elapsed = Stopwatch.StartNew();
        var sessionDirectory = Path.Combine(directory, role);
        Directory.CreateDirectory(sessionDirectory);
        var files = new List<string>();
        var errors = new List<string>();
        Observation? observation = null;
        IBrowserContext? context = null;
        IPage? page = null;
        var tracing = false;
        var stage = "authenticate in an unrecorded context";
        try
        {
            var loginContext = await Browser.NewContextAsync();
            string state;
            string inventoryUrl;
            try
            {
                var loginTab = await loginContext.NewPageAsync();
                var login = new LoginPage(loginTab);
                await login.OpenAsync();
                await login.LoginAsAsync(user, DemoPassword);
                await Expect(loginTab).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
                inventoryUrl = loginTab.Url;
                state = await loginContext.StorageStateAsync();
            }
            finally
            {
                await loginContext.CloseAsync();
            }

            stage = "start the recorded context";
            context = await Browser.NewContextAsync(new()
            {
                StorageState = state,
                RecordVideoDir = sessionDirectory
            });
            await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = false });
            tracing = true;
            page = await context.NewPageAsync();

            stage = "open the inventory";
            // Direct inventory navigation can return the SPA fallback with HTTP 404.
            await page.GotoAsync(inventoryUrl);
            var inventory = new InventoryPage(page);
            await Expect(page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
            await Expect(inventory.Product(Backpack)).ToBeVisibleAsync();

            stage = "exercise the scenario";
            observation = await observe(page, inventory);
        }
        catch (Exception exception)
        {
            // Raw browser exceptions can include form values and network data.
            errors.Add($"{stage}: {exception.GetType().Name}");
        }
        finally
        {
            if (page is not null)
            {
                await CollectAsync("capture screenshot", async () =>
                {
                    var path = Path.Combine(sessionDirectory, "screenshot.png");
                    await EvidenceScreenshot.CaptureAsync(page, path);
                    Register(path);
                });
            }

            if (context is not null)
            {
                if (tracing)
                {
                    await CollectAsync("save trace", async () =>
                    {
                        var path = Path.Combine(sessionDirectory, "trace.zip");
                        await context.Tracing.StopAsync(new() { Path = path });
                        Register(path);
                    });
                }

                var closed = await CollectAsync("close recorded context", () => context.CloseAsync());
                if (closed && page is not null)
                {
                    await CollectAsync("verify video", async () =>
                    {
                        var video = page.Video ?? throw new InvalidOperationException("No video was recorded.");
                        Register(await video.PathAsync());
                    });
                }
            }
        }

        return new Session(user, elapsed.ElapsedMilliseconds, observation, files, errors);

        void Register(string path)
        {
            if (new FileInfo(path).Length == 0)
                throw new IOException("Evidence file is empty.");
            files.Add(Path.GetRelativePath(directory, path));
        }

        async Task<bool> CollectAsync(string operation, Func<Task> collect)
        {
            try
            {
                await collect();
                return true;
            }
            catch (Exception exception)
            {
                errors.Add($"{operation}: {exception.GetType().Name}");
                return false;
            }
        }
    }

    private enum Outcome { Reproduced, NotReproduced, UnexpectedFailure }

    private sealed record Observation(bool MatchesExpected, bool MatchesKnownDefect, object State);

    private sealed record Session(
        string User, long DurationMs, Observation? Observation,
        IReadOnlyList<string> Evidence, IReadOnlyList<string> Errors);
}

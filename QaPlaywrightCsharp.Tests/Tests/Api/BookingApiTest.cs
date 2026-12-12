using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace QaPlaywrightCsharp.Tests.Tests.Api;

[TestFixture]
[Category("Api")]
[Category("Regression")]
public sealed class BookingApiTest
{
    private const string BaseUrl = "https://restful-booker.herokuapp.com/";
    private IPlaywright? _playwright;
    private IAPIRequestContext? _api;
    private readonly Dictionary<int, (string FirstName, string LastName)> _createdBookings = [];

    [SetUp]
    public async Task SetUp()
    {
        _createdBookings.Clear();
        _playwright = await Playwright.CreateAsync();
        _api = await _playwright.APIRequest.NewContextAsync(new APIRequestNewContextOptions
        {
            BaseURL = BaseUrl,
            ExtraHTTPHeaders = new Dictionary<string, string>
            {
                ["Accept"] = "application/json"
            }
        });
    }

    [TearDown]
    public async Task TearDown()
    {
        var testAlreadyFailed = TestContext.CurrentContext.Result.Outcome.Status == TestStatus.Failed;
        var cleanupFailures = new List<string>();

        try
        {
            if (_api is not null && _createdBookings.Count > 0)
            {
                try
                {
                    var authResponse = await _api.PostAsync("auth", new APIRequestContextOptions
                    {
                        Data = JsonSerializer.Serialize(new { username = "admin", password = "password123" }),
                        Headers = new Dictionary<string, string>
                        {
                            ["Content-Type"] = "application/json",
                            ["Accept"] = "application/json"
                        }
                    });

                    if (authResponse.Status != (int)HttpStatusCode.OK)
                    {
                        cleanupFailures.Add($"Authentication returned HTTP {authResponse.Status}.");
                    }
                    else
                    {
                        using var authBody = JsonDocument.Parse(await authResponse.TextAsync());
                        var token = authBody.RootElement.GetProperty("token").GetString();
                        if (string.IsNullOrWhiteSpace(token))
                        {
                            cleanupFailures.Add("Authentication response did not contain a usable token.");
                        }
                        else
                        {
                            foreach (var (bookingId, owner) in _createdBookings)
                            {
                                var check = await _api.GetAsync($"booking/{bookingId}");
                                if (check.Status == (int)HttpStatusCode.NotFound)
                                {
                                    TestContext.Progress.WriteLine("BOOKING_CLEANUP_ALREADY_ABSENT");
                                    continue;
                                }

                                if (check.Status != (int)HttpStatusCode.OK
                                    || !MatchesOwner(await check.TextAsync(), owner))
                                {
                                    cleanupFailures.Add("BOOKING_CLEANUP_OWNERSHIP_UNVERIFIED: DELETE skipped.");
                                    continue;
                                }

                                var deleteResponse = await _api.DeleteAsync($"booking/{bookingId}", new APIRequestContextOptions
                                {
                                    Headers = new Dictionary<string, string>
                                    {
                                        ["Cookie"] = $"token={token}"
                                    }
                                });

                                if (deleteResponse.Status != (int)HttpStatusCode.Created)
                                {
                                    cleanupFailures.Add($"BOOKING_CLEANUP_DELETE_FAILED: HTTP {deleteResponse.Status}.");
                                }
                                else
                                {
                                    TestContext.Progress.WriteLine("BOOKING_CLEANUP_DELETED");
                                }
                            }
                        }
                    }
                }
                catch (Exception exception)
                {
                    cleanupFailures.Add($"Cleanup raised {exception.GetType().Name}.");
                }
            }
        }
        finally
        {
            if (_api is not null)
            {
                try
                {
                    await _api.DisposeAsync();
                }
                catch (Exception exception)
                {
                    cleanupFailures.Add($"Disposing the API context raised {exception.GetType().Name}.");
                }
            }

            try
            {
                _playwright?.Dispose();
            }
            catch (Exception exception)
            {
                cleanupFailures.Add($"Disposing Playwright raised {exception.GetType().Name}.");
            }
        }

        if (cleanupFailures.Count == 0)
        {
            return;
        }

        var message = string.Join(" ", cleanupFailures);
        if (testAlreadyFailed)
        {
            TestContext.Progress.WriteLine($"Cleanup also failed; the original test failure is preserved. {message}");
            return;
        }

        Assert.Fail($"Test cleanup failed. {message}");
    }

    [Test]
    public async Task GetBookings_ShouldReturnBookingIdentifiers()
    {
        var response = await Api.GetAsync("booking");
        Assert.That(response.Status, Is.EqualTo((int)HttpStatusCode.OK));

        using var body = JsonDocument.Parse(await response.TextAsync());
        var bookings = body.RootElement;
        Assert.That(bookings.ValueKind, Is.EqualTo(JsonValueKind.Array));

        foreach (var booking in bookings.EnumerateArray())
        {
            Assert.That(booking.ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(booking.TryGetProperty("bookingid", out var bookingId), Is.True);
            Assert.That(bookingId.ValueKind, Is.EqualTo(JsonValueKind.Number));
            Assert.That(bookingId.TryGetInt32(out _), Is.True);
        }
    }

    [Test]
    public async Task GetMissingBooking_ShouldReturnNotFound()
    {
        var response = await Api.GetAsync("booking/0");

        Assert.That(response.Status, Is.EqualTo((int)HttpStatusCode.NotFound));
        Assert.That(await response.TextAsync(), Is.EqualTo("Not Found"));
    }

    [Test]
    public async Task CreateBooking_ShouldReturnCreatedBookingData()
    {
        var firstName = UniqueName("Api");
        var lastName = UniqueName("Test");
        var (response, body, checkIn, checkOut) = await CreateBookingAsync(firstName, lastName);
        using (body)
        {
            Assert.That(response.Status, Is.EqualTo((int)HttpStatusCode.OK));

            var result = body.RootElement.GetProperty("booking");
            Assert.That(body.RootElement.GetProperty("bookingid").GetInt32(), Is.GreaterThan(0));
            AssertBookingData(result, firstName, lastName, checkIn, checkOut);
        }
    }

    [Test]
    public async Task CreatedBooking_ShouldBeRetrievableById()
    {
        var firstName = UniqueName("Persist");
        var lastName = UniqueName("Test");
        var (createResponse, createdBody, checkIn, checkOut) = await CreateBookingAsync(firstName, lastName);
        using (createdBody)
        {
            Assert.That(createResponse.Status, Is.EqualTo((int)HttpStatusCode.OK));
            var bookingId = createdBody.RootElement.GetProperty("bookingid").GetInt32();

            var getResponse = await Api.GetAsync($"booking/{bookingId}");
            Assert.That(getResponse.Status, Is.EqualTo((int)HttpStatusCode.OK));

            using var retrievedBody = JsonDocument.Parse(await getResponse.TextAsync());
            var retrievedBooking = retrievedBody.RootElement;
            AssertBookingData(retrievedBooking, firstName, lastName, checkIn, checkOut);
        }
    }

    private IAPIRequestContext Api => _api ?? throw new InvalidOperationException("API context was not initialized.");

    private async Task<(IAPIResponse Response, JsonDocument Body, DateOnly CheckIn, DateOnly CheckOut)> CreateBookingAsync(
        string firstName,
        string lastName)
    {
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        var checkOut = checkIn.AddDays(3);
        var booking = new
        {
            firstname = firstName,
            lastname = lastName,
            totalprice = 175,
            depositpaid = true,
            bookingdates = new
            {
                checkin = checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                checkout = checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            },
            additionalneeds = "Breakfast"
        };

        var response = await Api.PostAsync("booking", new APIRequestContextOptions
        {
            Data = JsonSerializer.Serialize(booking),
            Headers = new Dictionary<string, string>
            {
                ["Content-Type"] = "application/json"
            }
        });

        var body = JsonDocument.Parse(await response.TextAsync());
        if (response.Status == (int)HttpStatusCode.OK
            && body.RootElement.TryGetProperty("bookingid", out var bookingIdElement)
            && bookingIdElement.TryGetInt32(out var bookingId)
            && bookingId > 0)
        {
            _createdBookings.TryAdd(bookingId, (firstName, lastName));
        }

        return (response, body, checkIn, checkOut);
    }

    private static bool MatchesOwner(string responseBody, (string FirstName, string LastName) owner)
    {
        try
        {
            using var body = JsonDocument.Parse(responseBody);
            var booking = body.RootElement;
            return booking.ValueKind == JsonValueKind.Object
                && booking.TryGetProperty("firstname", out var firstName)
                && firstName.ValueKind == JsonValueKind.String && firstName.GetString() == owner.FirstName
                && booking.TryGetProperty("lastname", out var lastName)
                && lastName.ValueKind == JsonValueKind.String && lastName.GetString() == owner.LastName;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void AssertBookingData(
        JsonElement booking,
        string firstName,
        string lastName,
        DateOnly checkIn,
        DateOnly checkOut)
    {
        Assert.That(booking.GetProperty("firstname").GetString(), Is.EqualTo(firstName));
        Assert.That(booking.GetProperty("lastname").GetString(), Is.EqualTo(lastName));
        Assert.That(booking.GetProperty("totalprice").GetInt32(), Is.EqualTo(175));
        Assert.That(booking.GetProperty("depositpaid").GetBoolean(), Is.True);

        var bookingDates = booking.GetProperty("bookingdates");
        Assert.That(
            bookingDates.GetProperty("checkin").GetString(),
            Is.EqualTo(checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        Assert.That(
            bookingDates.GetProperty("checkout").GetString(),
            Is.EqualTo(checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        Assert.That(booking.GetProperty("additionalneeds").GetString(), Is.EqualTo("Breakfast"));
    }

    private static string UniqueName(string prefix) => $"{prefix}{Guid.NewGuid():N}";
}

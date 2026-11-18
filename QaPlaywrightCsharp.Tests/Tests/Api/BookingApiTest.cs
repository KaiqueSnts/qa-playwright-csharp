using System.Net;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;

namespace QaPlaywrightCsharp.Tests.Tests.Api;

[TestFixture]
[Category("Api")]
[Category("Regression")]
public sealed class BookingApiTest
{
    private const string BaseUrl = "https://restful-booker.herokuapp.com/";
    private IPlaywright? _playwright;
    private IAPIRequestContext? _api;

    [SetUp]
    public async Task SetUp()
    {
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
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        _playwright?.Dispose();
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
        var (response, body) = await CreateBookingAsync(firstName, lastName);
        using (body)
        {
            Assert.That(response.Status, Is.EqualTo((int)HttpStatusCode.OK));

            var result = body.RootElement.GetProperty("booking");
            Assert.That(body.RootElement.GetProperty("bookingid").GetInt32(), Is.GreaterThan(0));
            Assert.That(result.GetProperty("firstname").GetString(), Is.EqualTo(firstName));
            Assert.That(result.GetProperty("lastname").GetString(), Is.EqualTo(lastName));
            Assert.That(result.GetProperty("totalprice").GetInt32(), Is.EqualTo(175));
            Assert.That(result.GetProperty("depositpaid").GetBoolean(), Is.True);
        }
    }

    [Test]
    public async Task CreatedBooking_ShouldBeRetrievableById()
    {
        var firstName = UniqueName("Persist");
        var lastName = UniqueName("Test");
        var (createResponse, createdBody) = await CreateBookingAsync(firstName, lastName);
        using (createdBody)
        {
            Assert.That(createResponse.Status, Is.EqualTo((int)HttpStatusCode.OK));
            var bookingId = createdBody.RootElement.GetProperty("bookingid").GetInt32();

            var getResponse = await Api.GetAsync($"booking/{bookingId}");
            Assert.That(getResponse.Status, Is.EqualTo((int)HttpStatusCode.OK));

            using var retrievedBody = JsonDocument.Parse(await getResponse.TextAsync());
            var retrievedBooking = retrievedBody.RootElement;
            Assert.That(retrievedBooking.GetProperty("firstname").GetString(), Is.EqualTo(firstName));
            Assert.That(retrievedBooking.GetProperty("lastname").GetString(), Is.EqualTo(lastName));
            Assert.That(retrievedBooking.GetProperty("totalprice").GetInt32(), Is.EqualTo(175));
            Assert.That(retrievedBooking.GetProperty("depositpaid").GetBoolean(), Is.True);
        }
    }

    private IAPIRequestContext Api => _api ?? throw new InvalidOperationException("API context was not initialized.");

    private async Task<(IAPIResponse Response, JsonDocument Body)> CreateBookingAsync(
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
                checkin = checkIn.ToString("yyyy-MM-dd"),
                checkout = checkOut.ToString("yyyy-MM-dd")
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
        return (response, body);
    }

    private static string UniqueName(string prefix) => $"{prefix}{Guid.NewGuid():N}";
}



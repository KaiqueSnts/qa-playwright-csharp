using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using QaPlaywrightCsharp.Tests.Pages;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

[TestFixture]
[Category("Web")]
[Category("Regression")]
public class InventoryTest : WebTestBase
{
    [Test]
    [Category("Smoke")]
    public async Task Inventory_ShouldDisplayProducts()
    {
        var inventoryPage = await OpenInventoryAsync();

        await Expect(inventoryPage.ProductItems).ToHaveCountAsync(6);
        await Expect(inventoryPage.ProductNames).ToHaveTextAsync(InventoryTestData.ProductNames);
    }

    [Test]
    public async Task AddingProducts_ShouldUpdateCartCount_AndOpenCart()
    {
        var inventoryPage = await OpenInventoryAsync();
        await inventoryPage.AddProductToCartAsync("Sauce Labs Backpack");
        await inventoryPage.AddProductToCartAsync("Sauce Labs Bike Light");

        await Expect(inventoryPage.CartBadge).ToHaveTextAsync("2");

        await inventoryPage.OpenCartAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/cart\.html$"));
    }

    private async Task<InventoryPage> OpenInventoryAsync()
    {
        var loginPage = new LoginPage(Page);
        await loginPage.OpenAsync();
        await loginPage.LoginAsAsync("standard_user", "secret_sauce");

        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
        return new InventoryPage(Page);
    }
}

internal static class InventoryTestData
{
    public const string BackpackName = "Sauce Labs Backpack";
    public const string BikeLightName = "Sauce Labs Bike Light";
    public const decimal BackpackPrice = 29.99m;
    public const decimal BikeLightPrice = 9.99m;
    public const decimal TaxRate = 0.08m;

    public static readonly string[] ProductNames =
    [
        BackpackName,
        BikeLightName,
        "Sauce Labs Bolt T-Shirt",
        "Sauce Labs Fleece Jacket",
        "Sauce Labs Onesie",
        "Test.allTheThings() T-Shirt (Red)"
    ];

    public static string FormatCurrency(decimal amount) =>
        amount.ToString("C2", CultureInfo.GetCultureInfo("en-US"));
}


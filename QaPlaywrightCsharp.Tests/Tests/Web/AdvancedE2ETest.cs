using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using QaPlaywrightCsharp.Tests.Pages;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

[TestFixture]
[Category("Web")]
[Category("Regression")]
public sealed class AdvancedE2ETest : WebTestBase
{
    [Test]
    public async Task PriceSorting_ShouldWorkInBothDirections()
    {
        var inventoryPage = await OpenInventoryAsync();

        await inventoryPage.SortProductsAsync("lohi");
        await Expect(inventoryPage.ProductNames).ToHaveTextAsync(new[]
        {
            "Sauce Labs Onesie",
            "Sauce Labs Bike Light",
            "Sauce Labs Bolt T-Shirt",
            "Test.allTheThings() T-Shirt (Red)",
            "Sauce Labs Backpack",
            "Sauce Labs Fleece Jacket"
        });

        await inventoryPage.SortProductsAsync("hilo");
        await Expect(inventoryPage.ProductNames).ToHaveTextAsync(new[]
        {
            "Sauce Labs Fleece Jacket",
            "Sauce Labs Backpack",
            "Sauce Labs Bolt T-Shirt",
            "Test.allTheThings() T-Shirt (Red)",
            "Sauce Labs Bike Light",
            "Sauce Labs Onesie"
        });
    }

    [Test]
    public async Task NameSorting_ShouldWorkInBothDirections()
    {
        var inventoryPage = await OpenInventoryAsync();

        await inventoryPage.SortProductsAsync("az");
        await Expect(inventoryPage.ProductNames).ToHaveTextAsync(new[]
        {
            "Sauce Labs Backpack",
            "Sauce Labs Bike Light",
            "Sauce Labs Bolt T-Shirt",
            "Sauce Labs Fleece Jacket",
            "Sauce Labs Onesie",
            "Test.allTheThings() T-Shirt (Red)"
        });

        await inventoryPage.SortProductsAsync("za");
        await Expect(inventoryPage.ProductNames).ToHaveTextAsync(new[]
        {
            "Test.allTheThings() T-Shirt (Red)",
            "Sauce Labs Onesie",
            "Sauce Labs Fleece Jacket",
            "Sauce Labs Bolt T-Shirt",
            "Sauce Labs Bike Light",
            "Sauce Labs Backpack"
        });
    }

    [Test]
    [Category("Smoke")]
    public async Task MultipleProductPurchase_ShouldCompleteWithCorrectTotals()
    {
        const string backpack = "Sauce Labs Backpack";
        const string bikeLight = "Sauce Labs Bike Light";
        var inventoryPage = await OpenInventoryAsync();
        var subtotal = await inventoryPage.GetProductPriceAsync(backpack)
            + await inventoryPage.GetProductPriceAsync(bikeLight);
        var tax = decimal.Round(subtotal * 0.08m, 2, MidpointRounding.AwayFromZero);
        var total = subtotal + tax;

        await inventoryPage.AddProductToCartAsync(backpack);
        await inventoryPage.AddProductToCartAsync(bikeLight);
        await Expect(inventoryPage.CartBadge).ToHaveTextAsync("2");
        await inventoryPage.OpenCartAsync();

        var cartPage = new CartPage(Page);
        await Expect(cartPage.CartItems).ToHaveCountAsync(2);
        await Expect(cartPage.Product(backpack)).ToContainTextAsync(backpack);
        await Expect(cartPage.Product(bikeLight)).ToContainTextAsync(bikeLight);
        await cartPage.StartCheckoutAsync();

        var checkoutPage = new CheckoutPage(Page);
        await checkoutPage.FillBuyerInformationAsync("Taylor", "Tester", "12345");
        await checkoutPage.ContinueAsync();
        await Expect(checkoutPage.ProductItems).ToHaveCountAsync(2);
        await Expect(checkoutPage.Subtotal).ToContainTextAsync(FormatCurrency(subtotal));
        await Expect(checkoutPage.Tax).ToContainTextAsync(FormatCurrency(tax));
        await Expect(checkoutPage.Total).ToContainTextAsync(FormatCurrency(total));

        await checkoutPage.FinishAsync();
        await Expect(checkoutPage.Confirmation).ToHaveTextAsync("Thank you for your order!");
    }

    [Test]
    public async Task RemovingProductAndContinuingShopping_ShouldKeepCartSynchronized()
    {
        const string removedProduct = "Sauce Labs Bike Light";
        const string remainingProduct = "Sauce Labs Backpack";
        var inventoryPage = await OpenInventoryAsync();
        await inventoryPage.AddProductToCartAsync(removedProduct);
        await inventoryPage.AddProductToCartAsync(remainingProduct);
        await inventoryPage.OpenCartAsync();

        var cartPage = new CartPage(Page);
        await cartPage.RemoveProductAsync(removedProduct);
        await Expect(cartPage.Product(removedProduct)).ToHaveCountAsync(0);
        await Expect(cartPage.CartBadge).ToHaveTextAsync("1");
        await cartPage.ContinueShoppingAsync();

        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
        var returnedInventory = new InventoryPage(Page);
        await Expect(returnedInventory.CartBadge).ToHaveTextAsync("1");
        await returnedInventory.OpenCartAsync();

        var updatedCart = new CartPage(Page);
        await Expect(updatedCart.CartItems).ToHaveCountAsync(1);
        await Expect(updatedCart.Product(removedProduct)).ToHaveCountAsync(0);
        await Expect(updatedCart.Product(remainingProduct)).ToContainTextAsync(remainingProduct);
    }

    [Test]
    public async Task CartItem_ShouldPersistAcrossInventoryAndProductDetailsNavigation()
    {
        const string productName = "Sauce Labs Backpack";
        var inventoryPage = await OpenInventoryAsync();
        await inventoryPage.AddProductToCartAsync(productName);
        await inventoryPage.OpenCartAsync();

        var cartPage = new CartPage(Page);
        await Expect(cartPage.Product(productName)).ToContainTextAsync(productName);
        await cartPage.ContinueShoppingAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));

        inventoryPage = new InventoryPage(Page);
        await inventoryPage.OpenProductDetailsAsync(productName);
        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory-item\.html\?id=\d+$"));
        await Expect(inventoryPage.ProductDetailName(productName)).ToHaveTextAsync(productName);
        await inventoryPage.BackToInventoryAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
        await Expect(inventoryPage.CartBadge).ToHaveTextAsync("1");
        await inventoryPage.OpenCartAsync();

        cartPage = new CartPage(Page);
        await Expect(cartPage.CartItems).ToHaveCountAsync(1);
        await Expect(cartPage.Product(productName)).ToContainTextAsync(productName);
    }

    private async Task<InventoryPage> OpenInventoryAsync()
    {
        var loginPage = new LoginPage(Page);
        await loginPage.OpenAsync();
        await loginPage.LoginAsAsync("standard_user", "secret_sauce");
        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
        return new InventoryPage(Page);
    }

    private static string FormatCurrency(decimal amount) =>
        amount.ToString("C2", CultureInfo.GetCultureInfo("en-US"));
}

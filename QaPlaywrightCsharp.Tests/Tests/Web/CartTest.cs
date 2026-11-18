using System.Text.RegularExpressions;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using QaPlaywrightCsharp.Tests.Pages;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

[TestFixture]
[Category("Web")]
[Category("Regression")]
public class CartTest : WebTestBase
{
    [Test]
    public async Task Cart_ShouldShowProductNameAndQuantity()
    {
        const string productName = "Sauce Labs Backpack";
        var cartPage = await OpenCartWithProductsAsync(productName);

        await Expect(cartPage.Product(productName)).ToContainTextAsync(productName);
        await Expect(cartPage.ProductQuantity(productName)).ToHaveTextAsync("1");
    }

    [Test]
    public async Task Cart_ShouldShowBothAddedProducts()
    {
        const string firstProduct = "Sauce Labs Backpack";
        const string secondProduct = "Sauce Labs Bike Light";
        var cartPage = await OpenCartWithProductsAsync(firstProduct, secondProduct);

        await Expect(cartPage.CartItems).ToHaveCountAsync(2);
        await Expect(cartPage.Product(firstProduct)).ToContainTextAsync(firstProduct);
        await Expect(cartPage.Product(secondProduct)).ToContainTextAsync(secondProduct);
    }

    [Test]
    public async Task RemovingProduct_ShouldRemoveItAndUpdateCartCount()
    {
        const string removedProduct = "Sauce Labs Backpack";
        const string remainingProduct = "Sauce Labs Bike Light";
        var cartPage = await OpenCartWithProductsAsync(removedProduct, remainingProduct);

        await Expect(cartPage.CartBadge).ToHaveTextAsync("2");
        await cartPage.RemoveProductAsync(removedProduct);

        await Expect(cartPage.Product(removedProduct)).ToHaveCountAsync(0);
        await Expect(cartPage.CartBadge).ToHaveTextAsync("1");
    }

    [Test]
    public async Task ContinueShopping_ShouldReturnToInventory()
    {
        var cartPage = await OpenCartWithProductsAsync("Sauce Labs Backpack");

        await cartPage.ContinueShoppingAsync();

        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
    }

    [Test]
    public async Task EmptyCart_ShouldHaveNoProducts()
    {
        var cartPage = await OpenEmptyCartAsync();

        await Expect(cartPage.CartItems).ToHaveCountAsync(0);
    }

    private async Task<CartPage> OpenCartWithProductsAsync(params string[] productNames)
    {
        var inventoryPage = await OpenInventoryAsync();
        foreach (var productName in productNames)
        {
            await inventoryPage.AddProductToCartAsync(productName);
        }

        await inventoryPage.OpenCartAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/cart\.html$"));
        return new CartPage(Page);
    }

    private async Task<CartPage> OpenEmptyCartAsync()
    {
        var inventoryPage = await OpenInventoryAsync();
        await inventoryPage.OpenCartAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/cart\.html$"));
        return new CartPage(Page);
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


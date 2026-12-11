using System.Text.RegularExpressions;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using QaPlaywrightCsharp.Tests.Pages;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

[TestFixture]
[Category("Web")]
[Category("Regression")]
public class CheckoutTest : WebTestBase
{
    [Test]
    [Category("Smoke")]
    public async Task Checkout_ShouldCompleteOrder()
    {
        var checkoutPage = await OpenCheckoutAsync();
        await checkoutPage.FillBuyerInformationAsync("Jane", "Doe", "12345");
        await checkoutPage.ContinueAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/checkout-step-two\.html$"));
        await checkoutPage.FinishAsync();

        await Expect(checkoutPage.Confirmation).ToHaveTextAsync("Thank you for your order!");
    }

    [Test]
    public async Task Checkout_ShouldRequireFirstName()
    {
        var checkoutPage = await OpenCheckoutAsync();
        await checkoutPage.FillBuyerInformationAsync("", "Doe", "12345");
        await checkoutPage.ContinueAsync();

        await Expect(checkoutPage.ErrorMessage).ToContainTextAsync("First Name is required");
    }

    [Test]
    public async Task Checkout_ShouldRequireLastName()
    {
        var checkoutPage = await OpenCheckoutAsync();
        await checkoutPage.FillBuyerInformationAsync("Jane", "", "12345");
        await checkoutPage.ContinueAsync();

        await Expect(checkoutPage.ErrorMessage).ToContainTextAsync("Last Name is required");
    }

    [Test]
    public async Task Checkout_ShouldRequirePostalCode()
    {
        var checkoutPage = await OpenCheckoutAsync();
        await checkoutPage.FillBuyerInformationAsync("Jane", "Doe", "");
        await checkoutPage.ContinueAsync();

        await Expect(checkoutPage.ErrorMessage).ToContainTextAsync("Postal Code is required");
    }

    [Test]
    public async Task CheckoutSummary_ShouldShowProductAndTotals()
    {
        var checkoutPage = await OpenCheckoutAsync();
        var expectedSubtotal = InventoryTestData.BackpackPrice;
        var expectedTax = decimal.Round(
            expectedSubtotal * InventoryTestData.TaxRate,
            2,
            MidpointRounding.AwayFromZero);
        var expectedTotal = expectedSubtotal + expectedTax;
        await checkoutPage.FillBuyerInformationAsync("Jane", "Doe", "12345");
        await checkoutPage.ContinueAsync();

        await Expect(checkoutPage.ProductItems).ToHaveCountAsync(1);
        await Expect(checkoutPage.ProductPrice(InventoryTestData.BackpackName))
            .ToHaveTextAsync(InventoryTestData.FormatCurrency(expectedSubtotal));
        await Expect(checkoutPage.Subtotal).ToHaveTextAsync($"Item total: {InventoryTestData.FormatCurrency(expectedSubtotal)}");
        await Expect(checkoutPage.Tax).ToHaveTextAsync($"Tax: {InventoryTestData.FormatCurrency(expectedTax)}");
        await Expect(checkoutPage.Total).ToHaveTextAsync($"Total: {InventoryTestData.FormatCurrency(expectedTotal)}");
    }

    [Test]
    public async Task CancelCheckout_ShouldReturnToCart()
    {
        var checkoutPage = await OpenCheckoutAsync();
        await checkoutPage.CancelAsync();

        await Expect(Page).ToHaveURLAsync(new Regex(@"/cart\.html$"));
    }

    private async Task<CheckoutPage> OpenCheckoutAsync()
    {
        var loginPage = new LoginPage(Page);
        await loginPage.OpenAsync();
        await loginPage.LoginAsAsync("standard_user", "secret_sauce");

        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
        var inventoryPage = new InventoryPage(Page);
        await inventoryPage.AddProductToCartAsync(InventoryTestData.BackpackName);
        await inventoryPage.OpenCartAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/cart\.html$"));

        var cartPage = new CartPage(Page);
        await cartPage.StartCheckoutAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/checkout-step-one\.html$"));
        return new CheckoutPage(Page);
    }
}

using Microsoft.Playwright;

namespace QaPlaywrightCsharp.Tests.Pages;

public sealed class CartPage(IPage page)
{
    private readonly ILocator _cartItems = page.Locator("[data-test='inventory-item']");
    private readonly ILocator _cartBadge = page.Locator("[data-test='shopping-cart-badge']");
    private readonly ILocator _checkoutButton = page.Locator("[data-test='checkout']");
    private readonly ILocator _continueShoppingButton = page.GetByRole(
        AriaRole.Button,
        new() { Name = "Continue Shopping", Exact = true });

    public ILocator CartItems => _cartItems;
    public ILocator CartBadge => _cartBadge;

    public ILocator Product(string productName) => _cartItems.Filter(new LocatorFilterOptions
    {
        Has = page.GetByText(productName, new() { Exact = true })
    });

    public ILocator ProductQuantity(string productName) =>
        Product(productName).Locator("[data-test='item-quantity']");

    public Task RemoveProductAsync(string productName) =>
        Product(productName).GetByRole(AriaRole.Button, new() { Name = "Remove", Exact = true })
            .ClickAsync();

    public Task ContinueShoppingAsync() => _continueShoppingButton.ClickAsync();

    public Task StartCheckoutAsync() => _checkoutButton.ClickAsync();
}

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

    // Wait for the exact rendered cart. Absence is considered only after an uninterrupted observation window.
    internal async Task<CartObservation> ObserveReadyCartAsync(string backpack, string fleece)
    {
        var token = Guid.NewGuid().ToString("N");
        var result = await page.WaitForFunctionAsync("""
            ({ backpack, fleece, token }) => {
                const list = document.querySelector('[data-test="cart-list"]');
                const visible = element => element.getClientRects().length > 0
                    && getComputedStyle(element).visibility === 'visible';
                const rows = list ? [...list.querySelectorAll('[data-test="inventory-item"]')].filter(visible) : [];
                const items = rows.map(row => ({
                    name: row.querySelector('[data-test="inventory-item-name"]')?.textContent?.trim(),
                    quantity: row.querySelector('[data-test="item-quantity"]')?.textContent?.trim()
                }));
                const badge = document.querySelector('[data-test="shopping-cart-badge"]')?.textContent?.trim();
                const backpackQuantity = items.find(item => item.name === backpack)?.quantity ?? null;
                const fleeceQuantity = items.find(item => item.name === fleece)?.quantity ?? null;
                const state = { badge, itemCount: items.length, backpackQuantity, fleeceQuantity };
                const exactlyBackpack = items.length === 1 && backpackQuantity === '1' && badge === '1';
                const exactlyBoth = items.length === 2 && backpackQuantity === '1'
                    && fleeceQuantity === '1' && badge === '2';
                const key = '__qaCartObservation';
                const now = performance.now();
                const previous = window[key];
                if (exactlyBoth) {
                    delete window[key];
                    return JSON.stringify(state);
                }
                if (!exactlyBackpack) {
                    delete window[key];
                    return false;
                }
                if (previous?.token !== token) window[key] = { token, since: now };
                if (now - window[key].since < 2000) return false;
                delete window[key];
                return JSON.stringify(state);
            }
            """, new { backpack, fleece, token }, new() { Timeout = 8000 });
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<CartObservation>(await result.JsonValueAsync<string>() ?? "null")
                ?? throw new InvalidOperationException("Cart observation did not return a state.");
        }
        finally
        {
            await result.DisposeAsync();
        }
    }

    internal sealed record CartObservation(
        [property: System.Text.Json.Serialization.JsonPropertyName("badge")] string Badge,
        [property: System.Text.Json.Serialization.JsonPropertyName("itemCount")] int ItemCount,
        [property: System.Text.Json.Serialization.JsonPropertyName("backpackQuantity")] string? BackpackQuantity,
        [property: System.Text.Json.Serialization.JsonPropertyName("fleeceQuantity")] string? FleeceQuantity);

    public Task RemoveProductAsync(string productName) =>
        Product(productName).GetByRole(AriaRole.Button, new() { Name = "Remove", Exact = true })
            .ClickAsync();

    public Task ContinueShoppingAsync() => _continueShoppingButton.ClickAsync();

    public Task StartCheckoutAsync() => _checkoutButton.ClickAsync();
}

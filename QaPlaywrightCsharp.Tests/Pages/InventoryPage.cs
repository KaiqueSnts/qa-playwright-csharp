using Microsoft.Playwright;

namespace QaPlaywrightCsharp.Tests.Pages;

public sealed class InventoryPage(IPage page)
{
    private readonly ILocator _productItems = page.Locator("[data-test='inventory-item']");
    private readonly ILocator _cartLink = page.Locator("[data-test='shopping-cart-link']");
    private readonly ILocator _cartBadge = page.Locator("[data-test='shopping-cart-badge']");

    public ILocator ProductItems => _productItems;
    public ILocator CartBadge => _cartBadge;

    public Task AddProductToCartAsync(string productName)
    {
        var product = _productItems.Filter(new LocatorFilterOptions
        {
            Has = page.GetByText(productName, new() { Exact = true })
        });

        return product.GetByRole(AriaRole.Button, new() { Name = "Add to cart", Exact = true })
            .ClickAsync();
    }

    public Task OpenCartAsync() => _cartLink.ClickAsync();
}



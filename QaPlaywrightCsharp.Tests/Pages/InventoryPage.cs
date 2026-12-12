using System.Globalization;
using Microsoft.Playwright;

namespace QaPlaywrightCsharp.Tests.Pages;

public sealed class InventoryPage(IPage page)
{
    private readonly ILocator _productItems = page.Locator("[data-test='inventory-item']");
    private readonly ILocator _productNames = page.Locator("[data-test='inventory-item-name']");
    private readonly ILocator _productPrices = page.Locator("[data-test='inventory-item-price']");
    private readonly ILocator _sortControl = page.Locator("[data-test='product-sort-container']");
    private readonly ILocator _cartLink = page.Locator("[data-test='shopping-cart-link']");
    private readonly ILocator _cartBadge = page.Locator("[data-test='shopping-cart-badge']");
    private readonly ILocator _backToProductsButton = page.Locator("[data-test='back-to-products']");
    private readonly ILocator _productDetails = page.Locator(".inventory_details_container[data-test='inventory-item']");

    public ILocator ProductItems => _productItems;
    public ILocator ProductNames => _productNames;
    public ILocator ProductPrices => _productPrices;
    public ILocator ProductDetailName => _productDetails.Locator("[data-test='inventory-item-name']");
    public ILocator ProductDetailPrice => _productDetails.Locator("[data-test='inventory-item-price']");
    public ILocator CartBadge => _cartBadge;

    public ILocator Product(string productName) => FindProduct(productName);

    public Task SortProductsAsync(string sortOption) => _sortControl.SelectOptionAsync(sortOption);

    public async Task<decimal> GetProductPriceAsync(string productName)
    {
        var priceText = await FindProduct(productName)
            .Locator("[data-test='inventory-item-price']")
            .InnerTextAsync();

        return decimal.Parse(priceText, NumberStyles.Currency, CultureInfo.GetCultureInfo("en-US"));
    }

    public Task AddProductToCartAsync(string productName)
    {
        var product = FindProduct(productName);
        return product.GetByRole(AriaRole.Button, new() { Name = "Add to cart", Exact = true })
            .ClickAsync();
    }

    public Task OpenProductDetailsAsync(string productName) =>
        FindProduct(productName).Locator("[data-test$='-title-link']").ClickAsync();

    public Task BackToInventoryAsync() => _backToProductsButton.ClickAsync();

    public Task OpenCartAsync() => _cartLink.ClickAsync();

    private ILocator FindProduct(string productName) => _productItems.Filter(new LocatorFilterOptions
    {
        Has = page.GetByText(productName, new() { Exact = true })
    });
}

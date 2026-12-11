using Microsoft.Playwright;

namespace QaPlaywrightCsharp.Tests.Pages;

public sealed class CheckoutPage(IPage page)
{
    private readonly ILocator _firstName = page.Locator("[data-test='firstName']");
    private readonly ILocator _lastName = page.Locator("[data-test='lastName']");
    private readonly ILocator _postalCode = page.Locator("[data-test='postalCode']");
    private readonly ILocator _errorMessage = page.Locator("[data-test='error']");
    private readonly ILocator _productItems = page.Locator("[data-test='inventory-item']");
    private readonly ILocator _subtotal = page.Locator("[data-test='subtotal-label']");
    private readonly ILocator _tax = page.Locator("[data-test='tax-label']");
    private readonly ILocator _total = page.Locator("[data-test='total-label']");
    private readonly ILocator _continueButton = page.Locator("[data-test='continue']");
    private readonly ILocator _cancelButton = page.Locator("[data-test='cancel']");
    private readonly ILocator _finishButton = page.Locator("[data-test='finish']");
    private readonly ILocator _confirmation = page.Locator("[data-test='complete-header']");

    public ILocator FirstName => _firstName;
    public ILocator LastName => _lastName;
    public ILocator PostalCode => _postalCode;
    public ILocator ErrorMessage => _errorMessage;
    public ILocator ProductItems => _productItems;
    public ILocator Subtotal => _subtotal;
    public ILocator Tax => _tax;
    public ILocator Total => _total;
    public ILocator Confirmation => _confirmation;

    public ILocator Product(string productName) => _productItems.Filter(new LocatorFilterOptions
    {
        Has = page.GetByText(productName, new() { Exact = true })
    });

    public ILocator ProductPrice(string productName) =>
        Product(productName).Locator("[data-test='inventory-item-price']");

    public async Task FillBuyerInformationAsync(string firstName, string lastName, string postalCode)
    {
        await _firstName.FillAsync(firstName);
        await _lastName.FillAsync(lastName);
        await _postalCode.FillAsync(postalCode);
    }

    public Task ContinueAsync() => _continueButton.ClickAsync();

    public Task CancelAsync() => _cancelButton.ClickAsync();

    public Task FinishAsync() => _finishButton.ClickAsync();
}

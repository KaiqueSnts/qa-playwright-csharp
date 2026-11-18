using Microsoft.Playwright;

namespace QaPlaywrightCsharp.Tests.Pages;

public sealed class LoginPage(IPage page)
{
    private const string Url = "https://www.saucedemo.com/";
    private readonly ILocator _username = page.GetByPlaceholder("Username");
    private readonly ILocator _password = page.GetByPlaceholder("Password");
    private readonly ILocator _loginButton = page.Locator("#login-button");
    private readonly ILocator _errorMessage = page.Locator("[data-test='error']");

    public ILocator ErrorMessage => _errorMessage;

    public Task OpenAsync() => page.GotoAsync(Url);

    public async Task LoginAsAsync(string username, string password)
    {
        await _username.FillAsync(username);
        await _password.FillAsync(password);
        await _loginButton.ClickAsync();
    }
}


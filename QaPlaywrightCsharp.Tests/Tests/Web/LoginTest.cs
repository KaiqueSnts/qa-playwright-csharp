using System.Text.RegularExpressions;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using QaPlaywrightCsharp.Tests.Pages;

namespace QaPlaywrightCsharp.Tests.Tests.Web;

[TestFixture]
[Category("Web")]
[Category("Regression")]
public class LoginTest : WebTestBase
{
    [Test]
    [Category("Smoke")]
    public async Task ValidLogin_ShouldOpenInventoryPage()
    {
        var loginPage = new LoginPage(Page);
        await loginPage.OpenAsync();
        await loginPage.LoginAsAsync("standard_user", "secret_sauce");

        await Expect(Page).ToHaveURLAsync(new Regex(@"/inventory\.html$"));
    }

    [Test]
    public async Task InvalidPassword_ShouldShowError()
    {
        var loginPage = await SubmitLoginAsync("standard_user", "wrong_password");

        await Expect(loginPage.ErrorMessage)
            .ToContainTextAsync("Username and password do not match any user in this service");
    }

    [Test]
    public async Task LockedUser_ShouldShowError()
    {
        var loginPage = await SubmitLoginAsync("locked_out_user", "secret_sauce");

        await Expect(loginPage.ErrorMessage)
            .ToContainTextAsync("Sorry, this user has been locked out.");
    }

    [Test]
    public async Task EmptyUsername_ShouldShowError()
    {
        var loginPage = await SubmitLoginAsync("", "secret_sauce");

        await Expect(loginPage.ErrorMessage).ToContainTextAsync("Username is required");
    }

    [Test]
    public async Task EmptyPassword_ShouldShowError()
    {
        var loginPage = await SubmitLoginAsync("standard_user", "");

        await Expect(loginPage.ErrorMessage).ToContainTextAsync("Password is required");
    }

    [Test]
    public async Task EmptyCredentials_ShouldShowUsernameRequiredError()
    {
        var loginPage = await SubmitLoginAsync("", "");

        await Expect(loginPage.ErrorMessage).ToContainTextAsync("Username is required");
    }

    private async Task<LoginPage> SubmitLoginAsync(string username, string password)
    {
        var loginPage = new LoginPage(Page);
        await loginPage.OpenAsync();
        await loginPage.LoginAsAsync(username, password);
        return loginPage;
    }
}


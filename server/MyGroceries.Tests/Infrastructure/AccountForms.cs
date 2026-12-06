using System.Net;
using System.Text.RegularExpressions;

namespace MyGroceries.Tests.Infrastructure;

/// <summary>
/// Drives the server-rendered account pages the way a browser does: GET the page, copy the form's hidden
/// fields (antiforgery token, form handler name), fill in the visible fields and POST.
/// </summary>
public static class AccountForms
{
    /// <summary>The password every test account uses; it satisfies the Identity password rules.</summary>
    public const string Password = "Str0ng!Passw0rd";

    public static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string path = "/Account/Register") =>
        SubmitAsync(client, path, "register", new()
        {
            ["Input.Email"] = email,
            ["Input.Password"] = Password,
            ["Input.ConfirmPassword"] = Password,
        });

    public static Task<HttpResponseMessage> SignInAsync(
        HttpClient client, string email, string password = Password, string path = "/Account/Login") =>
        SubmitAsync(client, path, "login", new()
        {
            ["Input.Email"] = email,
            ["Input.Password"] = password,
        });

    /// <summary>GETs <paramref name="path"/>, copies the hidden fields of the form named
    /// <paramref name="formName"/> and POSTs them back with <paramref name="fields"/>.</summary>
    public static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient client, string path, string formName, Dictionary<string, string> fields)
    {
        var html = await client.GetStringAsync(path);
        var body = FormHiddenFields(html, formName);
        foreach (var (k, v) in fields)
            body[k] = v;

        return await client.PostAsync(path, new FormUrlEncodedContent(body));
    }

    /// <summary>The hidden input values of the form named <paramref name="formName"/> in a page.</summary>
    public static Dictionary<string, string> FormHiddenFields(string html, string formName)
    {
        // Several forms may exist on one page; pick the one whose _handler names this form.
        var form = Regex.Matches(html, "<form[^>]*>.*?</form>", RegexOptions.Singleline)
            .Select(m => m.Value)
            .FirstOrDefault(f => Regex.IsMatch(f, $"name=\"_handler\"[^>]*value=\"{formName}\"|value=\"{formName}\"[^>]*name=\"_handler\""))
            ?? throw new InvalidOperationException($"The page has no form named '{formName}'.");
        return HiddenFields(form);
    }

    /// <summary>The hidden input values of an HTML fragment, by name.</summary>
    public static Dictionary<string, string> HiddenFields(string html)
    {
        var fields = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(html, "<input[^>]*type=\"hidden\"[^>]*>"))
        {
            var name = Regex.Match(m.Value, "name=\"([^\"]*)\"").Groups[1].Value;
            var value = Regex.Match(m.Value, "value=\"([^\"]*)\"").Groups[1].Value;
            fields[name] = WebUtility.HtmlDecode(value);
        }
        return fields;
    }

    /// <summary>The path a redirect points at, whether the Location header is absolute or relative.</summary>
    public static string LocationPath(HttpResponseMessage res) =>
        res.Headers.Location!.IsAbsoluteUri ? res.Headers.Location.AbsolutePath : res.Headers.Location.OriginalString;
}

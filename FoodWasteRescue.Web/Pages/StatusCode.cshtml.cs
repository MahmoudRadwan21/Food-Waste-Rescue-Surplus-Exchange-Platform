using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FoodWasteRescue.Web.Pages;

[IgnoreAntiforgeryToken]
public class StatusCodeModel : PageModel
{
    public string Heading { get; private set; } = "";
    public string Message { get; private set; } = "";

    public void OnGet(int code)
    {
        (Heading, Message) = code switch
        {
            404 => ("Page not found", "The page you are looking for does not exist or was moved."),
            403 => ("Access denied", "You do not have permission to open this page."),
            400 => ("Bad request", "The request could not be understood."),
            _ => ("Something went wrong", "Please try again in a moment.")
        };
    }
}
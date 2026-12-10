using Microsoft.AspNetCore.Mvc.Rendering;

namespace FoodWasteRescue.Web.Pages.Provider.Donations;

public record ItemRowModel(
    string Index,
    ListingItemInput Item,
    IReadOnlyList<string> Units,
    IReadOnlyList<SelectListItem> Categories);

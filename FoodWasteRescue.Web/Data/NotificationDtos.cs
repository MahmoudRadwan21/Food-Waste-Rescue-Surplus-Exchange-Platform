namespace FoodWasteRescue.Web.Data;

public record BulkNotificationRequest(int[] Ids, string Action);
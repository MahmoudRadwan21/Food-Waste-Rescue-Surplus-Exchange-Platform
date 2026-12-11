using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Reports;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public IndexModel(Database db) => _db = db;
    public Summary Totals { get; private set; } = new(0,0,0,0,0,0,0,0,0,0);
    public List<MonthRow> Months { get; private set; } = new();
    public List<StatusRow> ComplaintStatuses { get; private set; } = new();

    public void OnGet()
    {
        Totals = _db.Query(@"
SELECT
 (SELECT COUNT(*) FROM User_Account),
 (SELECT COUNT(*) FROM Food_Provider),
 (SELECT COUNT(*) FROM Recipient_Organization),
 (SELECT COUNT(*) FROM Food_Listing),
 (SELECT COUNT(*) FROM Food_Listing WHERE listing_status='Removed'),
 (SELECT COUNT(*) FROM Collection_Request),
 (SELECT COUNT(*) FROM Collection_Request WHERE request_status='Pending'),
 (SELECT COUNT(*) FROM Scheduled_Collection WHERE collection_status='Completed'),
 (SELECT COUNT(*) FROM User_Complaint),
 (SELECT COUNT(*) FROM User_Complaint WHERE complaint_status IN ('Open','Under Review'))",
            r => new Summary(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2),r.GetInt32(3),r.GetInt32(4),
                r.GetInt32(5),r.GetInt32(6),r.GetInt32(7),r.GetInt32(8),r.GetInt32(9))).First();

        Months = _db.Query(@"
WITH months AS (
 SELECT DATEFROMPARTS(YEAR(SYSDATETIME()),MONTH(SYSDATETIME()),1) AS month_start, 1 AS n
 UNION ALL SELECT DATEADD(MONTH,-1,month_start),n+1 FROM months WHERE n<6
)
SELECT m.month_start,
 (SELECT COUNT(*) FROM Food_Listing l WHERE l.created_at>=m.month_start AND l.created_at<DATEADD(MONTH,1,m.month_start)),
 (SELECT COUNT(*) FROM Collection_Request r WHERE r.request_date>=m.month_start AND r.request_date<DATEADD(MONTH,1,m.month_start)),
 (SELECT COUNT(*) FROM User_Complaint c WHERE c.complaint_date>=m.month_start AND c.complaint_date<DATEADD(MONTH,1,m.month_start))
FROM months m ORDER BY m.month_start DESC",
            r => new MonthRow(r.GetDateTime(0),r.GetInt32(1),r.GetInt32(2),r.GetInt32(3)));

        ComplaintStatuses = _db.Query(@"SELECT complaint_status,COUNT(*) FROM User_Complaint GROUP BY complaint_status ORDER BY complaint_status",
            r => new StatusRow(r.GetString(0),r.GetInt32(1)));
    }

    public record Summary(int Users,int Providers,int Recipients,int Listings,int RemovedListings,int Requests,int PendingRequests,int CompletedCollections,int Complaints,int OpenComplaints);
    public record MonthRow(DateTime Month,int Listings,int Requests,int Complaints);
    public record StatusRow(string Status,int Count);
}
